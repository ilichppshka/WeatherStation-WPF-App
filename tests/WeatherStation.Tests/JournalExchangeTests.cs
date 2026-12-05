using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using WeatherStation.Cities.Infrastructure;
using WeatherStation.Core.Persistence;
using WeatherStation.Observations.Application;
using WeatherStation.Observations.Domain;
using WeatherStation.Observations.Infrastructure;
using WeatherStation.Sensors.Domain;
using WeatherStation.Sensors.Infrastructure;
using Xunit;

namespace WeatherStation.Tests;

public sealed class JournalExchangeTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("weatherstation-exchange-");

    [Fact]
    public async Task JsonRoundTripsBothSourcesWithExactOffsetsZeroAndMissingValues()
    {
        var token = TestContext.Current.CancellationToken;
        using var stream = new MemoryStream();
        JournalTransferEntry[] original =
        [
            new(Guid.NewGuid(), new("Казань", "Татарстан", 55.8, 49.1),
                new(2026, 12, 4, 8, 30, 0, TimeSpan.FromHours(3)), ObservationSource.Manual, new(-2, 0, null), "Замер", ["Мороз"]),
            new(Guid.NewGuid(), new("Владивосток", "Приморский край", 43.1, 131.9),
                new(2026, 12, 4, 18, 30, 0, TimeSpan.FromHours(10)), ObservationSource.OpenMeteo, new(null, null, 2), "", []),
        ];
        await JournalJson.WriteAsync(stream, original, token);
        stream.Position = 0;
        var read = (await JournalJson.ReadAsync(stream, token)).Select(JournalJson.ReadEntry).ToArray();
        Assert.Equal(original.Length, read.Length);
        for (var index = 0; index < original.Length; index++)
        {
            var entry = original[index];
            Assert.True(entry.ObservedAt.EqualsExact(read[index].ObservedAt));
            Assert.Equal(entry.Tags, read[index].Tags);
            Assert.Equal(entry, read[index] with { Tags = entry.Tags });
        }
    }

    [Theory]
    [InlineData("""{"version":2,"observations":[]}""", "не поддерживается")]
    [InlineData("""{"version":1,"observations":[{"id":"test"}""", "Не удалось прочитать JSON")]
    [InlineData("""{"version":1,"observations":{}}""", "отсутствует массив")]
    public async Task InvalidEnvelopeIsRejected(string json, string expectedMessage)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var error = await Assert.ThrowsAsync<JournalFileException>(() => JournalJson.ReadAsync(stream, TestContext.Current.CancellationToken));
        Assert.Contains(expectedMessage, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExportUsesAllRowsAndPreservesPreviousFileIfReplacementFails()
    {
        var token = TestContext.Current.CancellationToken;
        var path = InDirectory("journal.json");
        using var database = new DatabaseFactory(InDirectory("weatherstation.db"));
        var store = new SqliteObservationStore(database, TimeProvider.System);
        var exchange = new JournalExchange(store);
        Assert.Equal(new JournalExportResult(path, 0), await exchange.ExportAsync(path, token));
        await using (var empty = File.OpenRead(path))
        {
            Assert.Empty(await JournalJson.ReadAsync(empty, token));
        }

        var journal = new ObservationJournal(store);
        var time = DateTimeOffset.UtcNow;
        await journal.AddManualAsync(new(1, time, new(-2, 0, null), "Москва", ["Мороз"]), token);
        await journal.SaveWeatherAsync(3, time, new(5, null, 7), token);
        var exported = await exchange.ExportAsync(path, token);
        Assert.Equal(new JournalExportResult(path, 2), exported);
        await using (var file = File.OpenRead(path))
        {
            var entries = (await JournalJson.ReadAsync(file, token)).Select(JournalJson.ReadEntry).ToList();
            var manual = Assert.Single(entries, entry => entry.Source == ObservationSource.Manual);
            Assert.Equal("Москва", manual.City.Name);
            Assert.Equal("Мороз", Assert.Single(manual.Tags));
            var weather = Assert.Single(entries, entry => entry.Source == ObservationSource.OpenMeteo);
            Assert.Equal("Казань", weather.City.Name);
            Assert.InRange(weather.City.Latitude, 55, 56);
        }

        var before = Directory.GetFiles(_directory.FullName).Order().ToArray();
        var contents = await File.ReadAllTextAsync(path, token);
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await Assert.ThrowsAsync<JournalFileException>(() => exchange.ExportAsync(path, token));
            Assert.Equal(contents, await File.ReadAllTextAsync(path, token));
        }

        Assert.Equal(before, Directory.GetFiles(_directory.FullName).Order().ToArray());
    }

    [Fact]
    public async Task RoundTripBetweenDatabasesPreservesIdsSourcesAndLocalEditsWithoutAlerts()
    {
        var token = TestContext.Current.CancellationToken;
        using var source = new DatabaseFactory(InDirectory("source.db"));
        using var target = new DatabaseFactory(InDirectory("target.db"));
        var original = new SqliteObservationStore(source, TimeProvider.System);
        var restored = new SqliteObservationStore(target, TimeProvider.System);
        var manual = Sample();
        var weather = Sample() with { Source = ObservationSource.OpenMeteo };
        await original.TryRestoreAsync(manual, token);
        await original.TryRestoreAsync(weather, token);
        var path = InDirectory("journal.json");
        await new JournalExchange(original).ExportAsync(path, token);
        var exchange = new JournalExchange(restored);
        var sensors = new SqliteSensorStore(target);
        await sensors.TryAddAsync(new(3, ObservationMetric.Temperature), new(ThresholdDirection.AtMost, 0), token);

        var report = await exchange.ImportAsync(path, new ProgressRecorder(), token);
        Assert.Equal(2, report.Added);
        Assert.Equal(0, report.Duplicates);
        Assert.Empty(report.Errors);
        Assert.Empty(await sensors.ListAlertsAsync(token));
        var entry = Assert.IsType<JournalEntry>(await restored.FindAsync(manual.Id, token));
        Assert.True(manual.ObservedAt.EqualsExact(entry.Observation.Data.ObservedAt));
        Assert.Equal(manual.Measurements, entry.Observation.Data.Measurements);
        Assert.Equal(ObservationSource.OpenMeteo, (await restored.FindAsync(weather.Id, token))?.Observation.Source);
        await new ObservationJournal(restored).EditAsync(manual.Id, entry.Observation.Data with { Note = "Моя правка" }, token);
        report = await exchange.ImportAsync(path, new ProgressRecorder(), token);
        Assert.Equal(0, report.Added);
        Assert.Equal(2, report.Duplicates);
        Assert.Equal("Моя правка", (await restored.FindAsync(manual.Id, token))?.Observation.Data.Note);
    }

    [Theory]
    [InlineData("observations-2026-12-05.json", 5)]
    [InlineData("observations-2026-12-08.json", 8)]
    [InlineData("observations-2026-12-15.json", 15)]
    public async Task ShippedDemoFileSupportsImportFilteringAndAllChartPeriods(string fileName, int showDay)
    {
        var token = TestContext.Current.CancellationToken;
        using var factory = new DatabaseFactory(InDirectory("demo.db"));
        var catalog = new SqliteCityCatalog(factory);
        var kazan = Assert.Single(await catalog.SearchAsync("Казань", token));
        var moscow = Assert.Single(await catalog.SearchAsync("Москва", token));
        Assert.Empty(await catalog.SearchAsync("Великий Новгород", token));

        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, showDay, 12, 0, 0, TimeSpan.FromHours(3)));
        clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("UTC+03", TimeSpan.FromHours(3), "UTC+03", "UTC+03"));
        var store = new SqliteObservationStore(factory, clock);
        var exchange = new JournalExchange(store);
        var path = Path.Combine(AppContext.BaseDirectory, "Demo", fileName);
        var report = await exchange.ImportAsync(path, new ProgressRecorder(), token);
        Assert.Equal(54, report.Added);
        Assert.Equal(0, report.Duplicates);
        Assert.False(report.Cancelled);
        Assert.Empty(report.Errors);

        Assert.Equal(kazan, Assert.Single(await catalog.SearchAsync("Казань", token)));
        Assert.Equal(moscow, Assert.Single(await catalog.SearchAsync("Москва", token)));
        var novgorod = Assert.Single(await catalog.SearchAsync("Великий Новгород", token));
        Assert.Equal("Новгородская область", novgorod.Region);
        var entries = await store.ListAsync(new(), token);
        var groups = entries.GroupBy(entry => entry.Observation.Data.CityId).ToDictionary(group => group.Key, group => group.Count());
        Assert.Equal(3, groups.Count);
        Assert.Equal(18, groups[kazan.Id]);
        Assert.Equal(18, groups[moscow.Id]);
        Assert.Equal(18, groups[novgorod.Id]);

        var filtered = await store.ListAsync(new(CityId: kazan.Id, Source: ObservationSource.Manual, Tag: "Утро"), token);
        Assert.NotEmpty(filtered);
        Assert.All(filtered, entry =>
        {
            Assert.Equal(kazan.Id, entry.Observation.Data.CityId);
            Assert.Equal(ObservationSource.Manual, entry.Observation.Source);
            Assert.Contains("Утро", entry.Observation.Data.Tags);
        });

        var chart = new ObservationChartQuery(store, clock);
        var week = await chart.LoadAsync(kazan.Id, 7, ObservationMetric.Temperature, token);
        Assert.Equal(6, week.Points.Count);
        Assert.Contains(week.Points.GroupBy(point => point.ObservedAt.Date),
            day => day.Select(point => point.ObservedAt).Distinct().Count() > 1);
        Assert.Equal(12, (await chart.LoadAsync(kazan.Id, 30, ObservationMetric.Temperature, token)).Points.Count);
        Assert.Equal(18, (await chart.LoadAsync(kazan.Id, 90, ObservationMetric.Temperature, token)).Points.Count);

        var repeated = await exchange.ImportAsync(path, new ProgressRecorder(), token);
        Assert.Equal(0, repeated.Added);
        Assert.Equal(54, repeated.Duplicates);
        Assert.False(repeated.Cancelled);
        Assert.Empty(repeated.Errors);
    }

    [Fact]
    public async Task ImportCountsExistingIdsAsDuplicatesBeforeValidatingOtherFields()
    {
        var token = TestContext.Current.CancellationToken;
        using var factory = new DatabaseFactory(InDirectory("weatherstation.db"));
        var store = new SqliteObservationStore(factory, TimeProvider.System);
        var existing = Sample();
        await store.TryRestoreAsync(existing with { Note = "Моя правка" }, token);
        var first = Sample();
        var invalid = Sample();
        var path = await WriteFileAsync([existing, first, first, invalid], token);
        var json = Assert.IsType<JsonObject>(JsonNode.Parse(await File.ReadAllTextAsync(path, token)));
        var rows = Assert.IsType<JsonArray>(json["observations"]);
        foreach (var index in new[] { 0, 2, 3 })
        {
            Assert.IsType<JsonObject>(rows[index])["source"] = "unknown";
        }

        await File.WriteAllTextAsync(path, json.ToJsonString(), token);

        var report = await new JournalExchange(store).ImportAsync(path, new ProgressRecorder(), token);

        Assert.Equal(1, report.Added);
        Assert.Equal(2, report.Duplicates);
        Assert.Equal("Запись 4: Неизвестный источник наблюдения.", Assert.Single(report.Errors));
        Assert.Equal("Моя правка", (await store.FindAsync(existing.Id, token))?.Observation.Data.Note);
        Assert.Null(await store.FindAsync(invalid.Id, token));
    }

    [Fact]
    public async Task ImportReusesCityAndTagsAndRollsBackAllDataForAFailedRow()
    {
        var token = TestContext.Current.CancellationToken;
        using var factory = new DatabaseFactory(InDirectory("weatherstation.db"));
        var cities = new SqliteCityCatalog(factory);
        await cities.AddAsync([new("Мирный", "Республика Саха", 62.5, 113.9)], token);
        var existing = Assert.Single(await cities.SearchAsync("Мирный", token));
        var store = new SqliteObservationStore(factory, TimeProvider.System);
        await store.TryRestoreAsync(Sample(), token);
        await using var db = await factory.OpenAsync(token);
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER RejectImportedObservation BEFORE INSERT ON Observations WHEN NEW.Note = 'Проблемная запись'
            BEGIN SELECT RAISE(ABORT, 'Test import write failure'); END
            """, token);
        var first = Sample() with { City = new(" мирный ", " РЕСПУБЛИКА САХА ", 60, 110), Tags = [" мороз ", "Вечер"] };
        var second = Sample() with { City = new("Мирный", "Архангельская область", 62.7, 40.3) };
        var invalid = Sample() with { Measurements = new(null, 110, null), City = new("Лишний", "Регион", 50, 50) };
        var failsToWrite = Sample() with
        {
            City = new("Дальний", "Регион", 52, 50), Note = "Проблемная запись", Tags = ["Несохранённый тег"],
        };
        var path = await WriteFileAsync([first, first with { Note = "Дубль" }, invalid, failsToWrite, second], token);
        var report = await new JournalExchange(store).ImportAsync(path, new ProgressRecorder(), token);
        Assert.Equal(2, report.Added);
        Assert.Equal(1, report.Duplicates);
        Assert.Collection(report.Errors,
            error => Assert.StartsWith("Запись 3: Влажность", error),
            error => Assert.StartsWith("Запись 4: Не удалось", error));
        var imported = Assert.IsType<JournalEntry>(await store.FindAsync(first.Id, token));
        Assert.Equal(existing.Id, imported.Observation.Data.CityId);
        Assert.Equal(first.Note, imported.Observation.Data.Note);
        Assert.Contains("Мороз", imported.Observation.Data.Tags);
        Assert.Contains("Вечер", imported.Observation.Data.Tags);
        Assert.Equal(2, imported.Observation.Data.Tags.Count);
        Assert.Contains(existing, await cities.SearchAsync("Мирный", token));
        Assert.Equal("Архангельская область", (await store.FindAsync(second.Id, token))?.Region);
        Assert.Empty(await cities.SearchAsync("Дальний", token));
        Assert.Empty(await cities.SearchAsync("Лишний", token));
        Assert.DoesNotContain("Несохранённый тег", await store.ListTagsAsync(token));
    }

    [Fact]
    public async Task CancelledImportKeepsCommittedRowsAndRetryRecognizesThem()
    {
        var token = TestContext.Current.CancellationToken;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var factory = new DatabaseFactory(InDirectory("weatherstation.db"));
        var store = new SqliteObservationStore(factory, TimeProvider.System);
        var exchange = new JournalExchange(store);
        var first = Sample();
        var second = Sample();
        var path = await WriteFileAsync([first, second], token);
        var progress = new ProgressRecorder(update =>
        {
            if (update.Processed == 1)
            {
                cancellation.Cancel();
            }
        });
        var report = await exchange.ImportAsync(path, progress, cancellation.Token);
        Assert.True(report.Cancelled);
        Assert.Equal(1, report.Added);
        Assert.Equal([new JournalImportProgress(0, null), new(0, 2), new(1, 2)], progress.Updates);
        Assert.NotNull(await store.FindAsync(first.Id, token));
        Assert.Null(await store.FindAsync(second.Id, token));

        report = await exchange.ImportAsync(path, new ProgressRecorder(), token);
        Assert.False(report.Cancelled);
        Assert.Equal(1, report.Added);
        Assert.Equal(1, report.Duplicates);
    }

    [Theory]
    [InlineData("")]
    [InlineData(",]}")]
    [InlineData("/* comment */]}")]
    public async Task MalformedFileDoesNotImportAnEarlierCompleteEntry(string arrayEnding)
    {
        var token = TestContext.Current.CancellationToken;
        using var factory = new DatabaseFactory(InDirectory("weatherstation.db"));
        var store = new SqliteObservationStore(factory, TimeProvider.System);
        var path = await WriteFileAsync([Sample()], token);
        var json = await File.ReadAllTextAsync(path, token);
        await File.WriteAllTextAsync(path, json[..json.LastIndexOf(']')] + arrayEnding, token);
        await Assert.ThrowsAsync<JournalFileException>(() => new JournalExchange(store).ImportAsync(path, new ProgressRecorder(), token));
        Assert.Empty(await store.ReadAllAsync(token));
    }

    private async Task<string> WriteFileAsync(IReadOnlyList<JournalTransferEntry> entries, CancellationToken token)
    {
        var path = InDirectory("import.json");
        await using var stream = File.Create(path);
        await JournalJson.WriteAsync(stream, entries, token);
        return path;
    }

    private static JournalTransferEntry Sample() =>
        new(Guid.NewGuid(), new("Казань", "Республика Татарстан", 55.8, 49.1),
            new(2026, 12, 4, 8, 30, 0, TimeSpan.FromHours(3)), ObservationSource.Manual, new(-2, 0, null), "Замер", ["Мороз"]);

    private sealed class ProgressRecorder(Action<JournalImportProgress>? callback = null) : IProgress<JournalImportProgress>
    {
        public List<JournalImportProgress> Updates { get; } = [];

        public void Report(JournalImportProgress value)
        {
            Updates.Add(value);
            callback?.Invoke(value);
        }
    }

    private string InDirectory(string name) => Path.Combine(_directory.FullName, name);

    public void Dispose() => _directory.Delete(recursive: true);
}
