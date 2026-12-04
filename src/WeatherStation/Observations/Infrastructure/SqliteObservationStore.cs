using System.IO;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WeatherStation.Core;
using WeatherStation.Core.Persistence;
using WeatherStation.Observations.Application;
using WeatherStation.Observations.Domain;

namespace WeatherStation.Observations.Infrastructure;

internal sealed class SqliteObservationStore(DatabaseFactory databases, TimeProvider clock) : IObservationStore
{
    public Task<IReadOnlyList<JournalEntry>> ListAsync(ObservationFilter filter, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<JournalEntry>>(async database =>
        {
            var query = WithDetails(database);
            var search = SearchKey.Normalize(filter.Search);
            if (search.Length > 0)
            {
                query = query.Where(row => row.City.NameKey.Contains(search) || row.City.RegionKey.Contains(search)
                    || row.NoteKey.Contains(search) || row.TagLinks.Any(link => link.Tag.NameKey.Contains(search)));
            }

            if (filter.CityId is { } cityId)
            {
                query = query.Where(row => row.CityId == cityId);
            }

            if (filter.Source is { } source)
            {
                query = query.Where(row => row.Source == (int)source);
            }

            if (filter.Tag is { } tag)
            {
                var key = SearchKey.Normalize(tag);
                query = query.Where(row => row.TagLinks.Any(link => link.Tag.NameKey == key));
            }

            if (filter.FromUtcTicks is { } from)
            {
                query = query.Where(row => row.ObservedAtUtcTicks >= from);
            }

            if (filter.UntilUtcTicks is { } until)
            {
                query = query.Where(row => row.ObservedAtUtcTicks < until);
            }

            var rows = await query.OrderByDescending(row => row.ObservedAtUtcTicks)
                .ThenBy(row => row.Id).ToListAsync(cancellationToken);
            return rows.ConvertAll(ToEntry);
        }, cancellationToken);

    public Task<JournalEntry?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        RunAsync(async database =>
        {
            var row = await WithDetails(database).SingleOrDefaultAsync(row => row.Id == id, cancellationToken);
            return row is null ? null : ToEntry(row);
        }, cancellationToken);

    public Task<IReadOnlyList<string>> ListTagsAsync(CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<string>>(async database =>
        {
            var names = await database.Tags.Select(row => row.Name).ToListAsync(cancellationToken);
            names.Sort(StringComparer.Create(new("ru-RU"), ignoreCase: true));
            return names;
        }, cancellationToken);

    public Task InsertAsync(Observation observation, CancellationToken cancellationToken = default) =>
        SaveAsync(observation, isNew: true, cancellationToken);

    public Task UpdateAsync(Observation observation, CancellationToken cancellationToken = default) =>
        SaveAsync(observation, isNew: false, cancellationToken);

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        RunAsync(async database =>
        {
            var deleted = await database.Observations.Where(row => row.Id == id).ExecuteDeleteAsync(cancellationToken);
            return deleted == 1 ? deleted : throw new ObservationException("Наблюдение больше не существует.");
        }, cancellationToken);

    private Task SaveAsync(Observation observation, bool isNew, CancellationToken cancellationToken) =>
        RunAsync(async database =>
        {
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            var row = isNew
                ? database.Observations.Add(new ObservationRow { Id = observation.Id }).Entity
                : await database.Observations.Include(item => item.TagLinks)
                    .SingleOrDefaultAsync(item => item.Id == observation.Id, cancellationToken)
                    ?? throw new ObservationException("Наблюдение больше не существует.");

            var data = observation.Data;
            row.CityId = data.CityId;
            row.ObservedAtUtcTicks = data.ObservedAt.UtcTicks;
            row.OffsetMinutes = (int)data.ObservedAt.Offset.TotalMinutes;
            row.Source = (int)observation.Source;
            (row.Temperature, row.Humidity, row.WindSpeed) = data.Measurements;
            row.Note = data.Note.Trim();
            row.NoteKey = SearchKey.Normalize(row.Note);
            await SetTagsAsync(database, row, data.Tags, cancellationToken);
            if (isNew)
            {
                await AddAlertsAsync(database, observation, cancellationToken);
            }

            var saved = await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return saved;
        }, cancellationToken);

    private async Task AddAlertsAsync(WeatherStationDatabase database, Observation observation, CancellationToken cancellationToken)
    {
        var data = observation.Data;
        var sensors = await database.Sensors.AsNoTracking().Where(row => row.CityId == data.CityId && row.Direction != null)
            .ToListAsync(cancellationToken);
        var triggeredAt = clock.GetUtcNow().UtcTicks;
        foreach (var sensor in sensors)
        {
            if (data.Measurements.GetValue(sensor.Metric) is not { } measurement ||
                sensor.GetThreshold() is not { } threshold || !threshold.Matches(measurement))
            {
                continue;
            }

            database.Alerts.Add(new AlertRow
            {
                ObservationId = observation.Id,
                Metric = sensor.Metric,
                CityId = data.CityId,
                Measurement = measurement,
                Direction = threshold.Direction,
                ThresholdValue = threshold.Value,
                TriggeredAtUtcTicks = triggeredAt,
            });
        }
    }

    private static async Task SetTagsAsync(WeatherStationDatabase database, ObservationRow row, IReadOnlyList<string> names,
        CancellationToken cancellationToken)
    {
        var tags = names.Select(name => name.Trim()).Where(name => name.Length > 0)
            .Select(name => (Name: name, Key: SearchKey.Normalize(name))).DistinctBy(tag => tag.Key).ToArray();
        foreach (var (name, key) in tags)
        {
            await database.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO Tags (Name, NameKey) VALUES ({name}, {key})
                ON CONFLICT(NameKey) DO NOTHING
                """, cancellationToken);
        }

        var keys = tags.Select(tag => tag.Key).ToArray();
        var tagIds = await database.Tags.Where(tag => keys.Contains(tag.NameKey)).Select(tag => tag.Id).ToListAsync(cancellationToken);
        row.TagLinks.RemoveAll(link => !tagIds.Contains(link.TagId));
        var linkedIds = row.TagLinks.Select(link => link.TagId).ToHashSet();
        row.TagLinks.AddRange(tagIds.Where(id => !linkedIds.Contains(id)).Select(id => new ObservationTagRow { TagId = id }));
    }

    private Task<T> RunAsync<T>(Func<WeatherStationDatabase, Task<T>> operation, CancellationToken cancellationToken) =>
        Task.Run(async () =>
        {
            try
            {
                await using var database = await databases.OpenAsync(cancellationToken);
                return await operation(database);
            }
            catch (Exception exception) when (exception is SqliteException or DbUpdateException or IOException or UnauthorizedAccessException)
            {
                throw new ObservationException($"Не удалось открыть или обновить журнал. {exception.GetBaseException().Message}", exception);
            }
        }, cancellationToken);

    private static IQueryable<ObservationRow> WithDetails(WeatherStationDatabase database) =>
        database.Observations.AsNoTracking().Include(row => row.City).Include(row => row.TagLinks).ThenInclude(link => link.Tag);

    private static JournalEntry ToEntry(ObservationRow row)
    {
        var observedAt = new DateTimeOffset(row.ObservedAtUtcTicks, TimeSpan.Zero).ToOffset(TimeSpan.FromMinutes(row.OffsetMinutes));
        var draft = new ObservationDraft(row.CityId, observedAt, new(row.Temperature, row.Humidity, row.WindSpeed), row.Note,
            [.. row.TagLinks.Select(link => link.Tag.Name).Order()]);
        return new JournalEntry(new Observation(row.Id, (ObservationSource)row.Source, draft), row.City.Name, row.City.Region);
    }
}
