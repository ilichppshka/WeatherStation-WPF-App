using System.IO;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using WeatherStation.Cities.Infrastructure;
using WeatherStation.Core.Persistence;
using WeatherStation.Observations.Application;
using WeatherStation.Observations.Domain;
using WeatherStation.Observations.Infrastructure;
using WeatherStation.Sensors.Application;
using WeatherStation.Sensors.Domain;
using WeatherStation.Sensors.Infrastructure;
using WeatherStation.Sensors.Presentation;
using Xunit;

namespace WeatherStation.Tests;

public sealed class SqliteSensorTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("weatherstation-sensors-");

    [Fact]
    public async Task MigrationPreservesObservationsAndTagsAndEnforcesUniqueSensorKeys()
    {
        var token = TestContext.Current.CancellationToken;
        var path = Path.Combine(_directory.FullName, "weatherstation.db");
        var observationId = Guid.NewGuid();
        await using (var oldDatabase = new WeatherStationDatabase(DatabaseFactory.CreateOptions(path)))
        {
            await oldDatabase.Database.MigrateAsync("20261201000000_AddObservations", token);
            await oldDatabase.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO Observations (Id, CityId, ObservedAtUtcTicks, OffsetMinutes, Source, Temperature, Note, NoteKey)
                VALUES ({observationId}, 3, 0, 0, {(int)ObservationSource.Manual}, -2, '', '')
                """, token);
            oldDatabase.Set<ObservationTagRow>().Add(new ObservationTagRow
            {
                ObservationId = observationId,
                Tag = new TagRow { Name = "Мороз", NameKey = "МОРОЗ" },
            });
            await oldDatabase.SaveChangesAsync(token);
        }

        using var factory = new DatabaseFactory(path);
        await using var database = await factory.OpenAsync(token);
        Assert.False(database.Database.HasPendingModelChanges());
        var observation = await database.Observations.Include(row => row.TagLinks).ThenInclude(link => link.Tag).SingleAsync(token);
        Assert.Equal(observationId, observation.Id);
        Assert.Equal(-2, observation.Temperature);
        Assert.Null(observation.AddedAtUtcTicks);
        Assert.Equal("Мороз", Assert.Single(observation.TagLinks).Tag.Name);
        Assert.Empty(await database.Alerts.ToListAsync(token));

        var metric = (int)ObservationMetric.Temperature;
        await database.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO Sensors (CityId, Metric) VALUES (3, {metric})", token);
        var conflict = await Assert.ThrowsAsync<SqliteException>(() =>
            database.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO Sensors (CityId, Metric) VALUES (3, {metric})", token));
        Assert.Equal(1555, conflict.SqliteExtendedErrorCode);
    }

    [Fact]
    public async Task SensorsKeepOneRulePerCityAndMetricAcrossRestarts()
    {
        var token = TestContext.Current.CancellationToken;
        var path = Path.Combine(_directory.FullName, "weatherstation.db");
        var key = new SensorKey(3, ObservationMetric.Temperature);
        var threshold = new SensorThreshold(ThresholdDirection.AtMost, 0);
        using (var factory = new DatabaseFactory(path))
        {
            var sensors = new SqliteSensorStore(factory);
            Assert.True(await sensors.TryAddAsync(key, threshold, token));
            Assert.False(await sensors.TryAddAsync(key, threshold with { Value = 5 }, token));
            Assert.True(await sensors.TryAddAsync(key with { CityId = 1 }, threshold, token));
            Assert.True(await sensors.TryAddAsync(key with { Metric = ObservationMetric.WindSpeed }, null, token));
        }

        using var reopened = new DatabaseFactory(path);
        var store = new SqliteSensorStore(reopened);
        Assert.Equal(threshold, Assert.Single(await store.ListSensorsAsync(token), entry => entry.Key == key).Threshold);
        await store.UpdateAsync(key, threshold with { Direction = ThresholdDirection.AtLeast }, token);
        var updated = Assert.Single(await store.ListSensorsAsync(token), entry => entry.Key == key);
        Assert.Equal(ThresholdDirection.AtLeast, updated.Threshold?.Direction);
        await store.UpdateAsync(key, null, token);
        Assert.Null(Assert.Single(await store.ListSensorsAsync(token), entry => entry.Key == key).Threshold);
        await store.DeleteAsync(key, token);
        Assert.DoesNotContain(await store.ListSensorsAsync(token), entry => entry.Key == key);
        Assert.True(await store.TryAddAsync(key, threshold, token));
    }

    [Fact]
    public async Task ManualEntryCreatesOnlyMatchingAlertsForItsCity()
    {
        var token = TestContext.Current.CancellationToken;
        using var factory = new DatabaseFactory(Path.Combine(_directory.FullName, "weatherstation.db"));
        var sensors = new SqliteSensorStore(factory);
        await sensors.TryAddAsync(new(3, ObservationMetric.Temperature), new(ThresholdDirection.AtMost, 0), token);
        await sensors.TryAddAsync(new(3, ObservationMetric.Humidity), new(ThresholdDirection.AtMost, 0), token);
        await sensors.TryAddAsync(new(3, ObservationMetric.WindSpeed), new(ThresholdDirection.AtLeast, 15), token);
        await sensors.TryAddAsync(new(1, ObservationMetric.Temperature), null, token);

        var journal = new ObservationJournal(new SqliteObservationStore(factory, TimeProvider.System));
        var time = TimeProvider.System.GetUtcNow();
        await journal.AddManualAsync(new(3, time, new(null, 0, 15), "", []), token);
        await journal.AddManualAsync(new(1, time, new(-2, 0, 15), "", []), token);

        await using var database = await factory.OpenAsync(token);
        var alerts = await database.Alerts.OrderBy(row => row.Metric).ToListAsync(token);
        Assert.Collection(alerts,
            humidity => Assert.Equal(ObservationMetric.Humidity, humidity.Metric),
            wind => Assert.Equal(ObservationMetric.WindSpeed, wind.Metric));
        var observations = await database.Observations.ToListAsync(token);
        var matched = Assert.Single(observations, row => row.CityId == 3);
        Assert.All(alerts, alert => Assert.Equal(matched.Id, alert.ObservationId));
        Assert.Contains(observations, row => row.CityId == 1);
    }

    [Fact]
    public async Task AlertWriteFailureRollsBackObservationTagsAndOtherAlerts()
    {
        var token = TestContext.Current.CancellationToken;
        using var factory = new DatabaseFactory(Path.Combine(_directory.FullName, "weatherstation.db"));
        var sensors = new SqliteSensorStore(factory);
        await sensors.TryAddAsync(new(3, ObservationMetric.Temperature), new(ThresholdDirection.AtMost, 0), token);
        await sensors.TryAddAsync(new(3, ObservationMetric.WindSpeed), new(ThresholdDirection.AtLeast, 15), token);
        await using var database = await factory.OpenAsync(token);
        await database.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER RejectWindAlert BEFORE INSERT ON Alerts WHEN NEW.Metric = 3
            BEGIN SELECT RAISE(ABORT, 'Test alert write failure'); END
            """, token);

        var journal = new ObservationJournal(new SqliteObservationStore(factory, TimeProvider.System));
        var draft = new ObservationDraft(3, TimeProvider.System.GetUtcNow(), new(-2, null, 15), "", ["Мороз"]);
        await Assert.ThrowsAsync<ObservationException>(() => journal.AddManualAsync(draft, token));
        Assert.Empty(await database.Observations.ToListAsync(token));
        Assert.Empty(await database.Alerts.ToListAsync(token));
        Assert.Empty(await database.Tags.ToListAsync(token));

        await database.Database.ExecuteSqlRawAsync("DROP TRIGGER RejectWindAlert", token);
        await journal.AddManualAsync(draft, token);
        Assert.Single(await database.Observations.ToListAsync(token));
        Assert.Equal(2, await database.Alerts.CountAsync(token));
        Assert.Single(await database.Tags.ToListAsync(token));
    }

    [Fact]
    public async Task HistoryKeepsOriginalReadingAndRuleUntilTheObservationIsDeleted()
    {
        var token = TestContext.Current.CancellationToken;
        var path = Path.Combine(_directory.FullName, "weatherstation.db");
        var time = new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(time);
        using var factory = new DatabaseFactory(path);
        var sensors = new SqliteSensorStore(factory);
        var observations = new SqliteObservationStore(factory, clock);
        var journal = new ObservationJournal(observations);
        var temperature = new SensorKey(3, ObservationMetric.Temperature);
        var threshold = new SensorThreshold(ThresholdDirection.AtMost, 0);
        await sensors.TryAddAsync(temperature, threshold, token);
        await sensors.TryAddAsync(new(3, ObservationMetric.WindSpeed), new(ThresholdDirection.AtLeast, 15), token);
        var draft = new ObservationDraft(3, time, new(-2, null, 15), "", []);
        await journal.AddManualAsync(draft, token);
        var firstId = (await observations.ListAsync(new(), token)).Single().Observation.Id;

        clock.Advance(TimeSpan.FromMinutes(1));
        await journal.AddManualAsync(draft with { ObservedAt = time.AddDays(-7), Measurements = new(-1, null, null) }, token);
        await journal.EditAsync(firstId, draft with { CityId = 1, Measurements = new(2, null, null) }, token);
        await sensors.UpdateAsync(temperature, threshold with { Value = 10 }, token);
        await sensors.DeleteAsync(temperature, token);

        using var reopened = new DatabaseFactory(path);
        var history = new SqliteSensorStore(reopened);
        var alerts = await history.ListAlertsAsync(token);
        Assert.Equal(3, alerts.Count);
        var latest = alerts[0];
        Assert.NotEqual(firstId, latest.ObservationId);
        Assert.Equal(clock.GetUtcNow(), latest.TriggeredAt);
        var original = Assert.Single(alerts, alert => alert.ObservationId == firstId && alert.Metric == ObservationMetric.Temperature);
        Assert.Equal(time, original.TriggeredAt);
        Assert.Equal("Казань", original.CityName);
        Assert.Equal(threshold, original.Threshold);
        Assert.Equal(-2, original.Measurement);
        Assert.Equal(2, (await observations.FindAsync(firstId, token))?.Observation.Data.Measurements.Temperature);

        await observations.DeleteAsync(firstId, token);
        Assert.Equal(latest, Assert.Single(await history.ListAlertsAsync(token)));
    }

    [Fact]
    public async Task SensorEditorValidatesDraftAndOffersToEditAnExistingPair()
    {
        var token = TestContext.Current.CancellationToken;
        using var factory = new DatabaseFactory(Path.Combine(_directory.FullName, "weatherstation.db"));
        var sensors = new SqliteSensorStore(factory);
        var cities = await new SqliteCityCatalog(factory).SearchAsync("", token);
        var city = Assert.Single(cities, item => item.Id == 3);
        var option = SensorMetricOption.For(ObservationMetric.Humidity);
        var condition = SensorConditionOption.For(ThresholdDirection.AtMost);
        var key = new SensorKey(city.Id, option.Value);
        var original = new SensorThreshold(ThresholdDirection.AtMost, 75.5);
        await sensors.TryAddAsync(key, original, token);
        var editor = new SensorEditorViewModel(sensors, cities, null)
        {
            SelectedCity = city,
            Metric = option,
            Condition = condition,
            ThresholdText = "110",
        };

        await editor.SaveCommand.ExecuteAsync(null);
        Assert.False(editor.Saved);
        Assert.NotNull(editor.Error);
        Assert.Equal("110", editor.ThresholdText);

        editor.ThresholdText = "30";
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.True(editor.HasDuplicate);
        Assert.Equal(original, Assert.Single(await sensors.ListSensorsAsync(token)).Threshold);
        editor.EditDuplicateCommand.Execute(null);
        Assert.False(editor.CanChoosePair);
        Assert.Equal("75,5", editor.ThresholdText);
        editor.Condition = SensorConditionOption.For(null);
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.True(editor.Saved);
        Assert.Null(Assert.Single(await sensors.ListSensorsAsync(token)).Threshold);
    }

    public void Dispose() => _directory.Delete(recursive: true);
}
