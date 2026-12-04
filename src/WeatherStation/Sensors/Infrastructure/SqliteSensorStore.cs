using System.IO;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WeatherStation.Core.Persistence;
using WeatherStation.Sensors.Application;
using WeatherStation.Sensors.Domain;

namespace WeatherStation.Sensors.Infrastructure;

internal sealed class SqliteSensorStore(DatabaseFactory databases) : ISensorStore, IAlertHistory
{
    public Task<IReadOnlyList<SensorEntry>> ListSensorsAsync(CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<SensorEntry>>(async database =>
        {
            var rows = await database.Sensors.AsNoTracking().Include(row => row.City)
                .OrderBy(row => row.City.NameKey).ThenBy(row => row.City.RegionKey).ThenBy(row => row.Metric)
                .ToListAsync(cancellationToken);
            return rows.ConvertAll(row => new SensorEntry(
                new(row.CityId, row.Metric), row.City.Name, row.City.Region, row.GetThreshold()));
        }, cancellationToken);

    public Task<IReadOnlyList<AlertEntry>> ListAlertsAsync(CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<AlertEntry>>(async database =>
        {
            var rows = await database.Alerts.AsNoTracking().Include(row => row.City)
                .OrderByDescending(row => row.TriggeredAtUtcTicks).ThenBy(row => row.ObservationId).ThenBy(row => row.Metric)
                .ToListAsync(cancellationToken);
            return rows.ConvertAll(row => new AlertEntry(row.ObservationId, row.Metric,
                row.City.Name, row.City.Region, new(row.TriggeredAtUtcTicks, TimeSpan.Zero),
                row.Measurement, new(row.Direction, row.ThresholdValue)));
        }, cancellationToken);

    public Task<bool> TryAddAsync(SensorKey key, SensorThreshold? threshold, CancellationToken cancellationToken = default)
    {
        Validate(key, threshold);
        var direction = (int?)threshold?.Direction;
        return RunAsync(async database => await database.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Sensors (CityId, Metric, Direction, ThresholdValue)
            VALUES ({key.CityId}, {(int)key.Metric}, {direction}, {threshold?.Value})
            ON CONFLICT(CityId, Metric) DO NOTHING
            """, cancellationToken) == 1, cancellationToken);
    }

    public Task UpdateAsync(SensorKey key, SensorThreshold? threshold, CancellationToken cancellationToken = default)
    {
        Validate(key, threshold);
        return RunAsync(async database =>
        {
            var count = await Find(database, key).ExecuteUpdateAsync(setters => setters
                .SetProperty(row => row.Direction, threshold?.Direction)
                .SetProperty(row => row.ThresholdValue, threshold?.Value), cancellationToken);
            return RequireSensor(count);
        }, cancellationToken);
    }

    public Task DeleteAsync(SensorKey key, CancellationToken cancellationToken = default) =>
        RunAsync(async database => RequireSensor(await Find(database, key).ExecuteDeleteAsync(cancellationToken)), cancellationToken);

    private static IQueryable<SensorRow> Find(WeatherStationDatabase database, SensorKey key) =>
        database.Sensors.Where(row => row.CityId == key.CityId && row.Metric == key.Metric);

    private static int RequireSensor(int affected) =>
        affected == 1 ? affected : throw new SensorException("Датчик больше не существует.");

    private static void Validate(SensorKey key, SensorThreshold? threshold)
    {
        if (key.CityId <= 0 || !Enum.IsDefined(key.Metric))
        {
            throw new SensorException("Выберите город и погодный показатель.");
        }

        if (threshold?.GetValidationError(key.Metric) is { } error)
        {
            throw new SensorException(error);
        }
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
                throw new SensorException($"Не удалось открыть или обновить данные датчиков и предупреждений. {exception.GetBaseException().Message}",
                    exception);
            }
        }, cancellationToken);
}
