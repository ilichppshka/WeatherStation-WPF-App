using System.IO;
using System.Windows.Data;
using Microsoft.Extensions.Time.Testing;
using WeatherStation.Cities.Infrastructure;
using WeatherStation.Core.Persistence;
using WeatherStation.Observations.Application;
using WeatherStation.Observations.Domain;
using WeatherStation.Observations.Infrastructure;
using WeatherStation.Observations.Presentation;
using Xunit;

namespace WeatherStation.Tests;

public sealed class SqliteObservationStoreTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("weatherstation-observations-");

    [Fact]
    public async Task ReopeningPreservesBothSourcesAndUpdatingOrDeletingAffectsOnlyTheTarget()
    {
        var token = TestContext.Current.CancellationToken;
        var date = new DateTimeOffset(2026, 12, 1, 21, 12, 30, TimeSpan.FromHours(10));
        var addedAt = date.AddDays(1).ToUniversalTime();
        var clock = new FakeTimeProvider(addedAt);
        Guid manualId;
        Guid weatherId;
        using (var factory = CreateFactory())
        {
            var store = new SqliteObservationStore(factory, clock);
            var journal = new ObservationJournal(store);
            await journal.AddManualAsync(new(1, date, new(-5, null, null), "Вечер", []), token);
            await journal.SaveWeatherAsync(5, date.AddMinutes(10), new(1, null, 2), token);
            var entries = await store.ListAsync(new(), token);
            manualId = entries.Single(entry => entry.Observation.Source == ObservationSource.Manual).Observation.Id;
            weatherId = entries.Single(entry => entry.Observation.Source == ObservationSource.OpenMeteo).Observation.Id;
        }

        using var reopened = CreateFactory();
        var reopenedStore = new SqliteObservationStore(reopened, TimeProvider.System);
        var weather = Assert.IsType<JournalEntry>(await reopenedStore.FindAsync(weatherId, token));
        Assert.Equal("Владивосток", weather.CityName);
        Assert.True(date.AddMinutes(10).EqualsExact(weather.Observation.Data.ObservedAt));
        Assert.Equal(new WeatherMeasurements(1, null, 2), weather.Observation.Data.Measurements);
        Assert.Null(weather.Observation.AddedAt);
        var manual = Assert.IsType<JournalEntry>(await reopenedStore.FindAsync(manualId, token));
        Assert.Equal(addedAt, manual.Observation.AddedAt);
        await new ObservationJournal(reopenedStore).EditAsync(manualId,
            manual.Observation.Data with { Measurements = new(0, 60, null) }, token);
        var updated = Assert.IsType<JournalEntry>(await reopenedStore.FindAsync(manualId, token));
        Assert.Equal(new WeatherMeasurements(0, 60, null), updated.Observation.Data.Measurements);
        Assert.True(date.EqualsExact(updated.Observation.Data.ObservedAt));
        Assert.Equal(ObservationSource.Manual, updated.Observation.Source);
        Assert.Equal(addedAt, updated.Observation.AddedAt);

        await reopenedStore.DeleteAsync(manualId, token);
        Assert.Null(await reopenedStore.FindAsync(manualId, token));
        Assert.Equal(weatherId, Assert.Single(await reopenedStore.ListAsync(new(), token)).Observation.Id);
    }

    [Fact]
    public async Task TagsAreSharedAndAnUnsuccessfulSaveRollsThemBack()
    {
        var token = TestContext.Current.CancellationToken;
        using var factory = CreateFactory();
        var store = new SqliteObservationStore(factory, TimeProvider.System);
        var journal = new ObservationJournal(store);
        var draft = new ObservationDraft(3, DateTimeOffset.UnixEpoch, new(-2, null, null), "", ["Мороз", "Утро"]);
        await journal.AddManualAsync(draft, token);
        var first = Assert.Single(await store.ListAsync(new(), token)).Observation;

        await journal.AddManualAsync(draft with { Tags = [" мороз ", "Вечер", "МОРОЗ"] }, token);
        var second = Assert.Single(await store.ListAsync(new(), token), entry => entry.Observation.Id != first.Id).Observation;
        Assert.Equal(2, second.Data.Tags.Count);
        Assert.Contains("Мороз", second.Data.Tags);
        Assert.Equal(3, (await store.ListTagsAsync(token)).Count);

        await Assert.ThrowsAsync<ObservationException>(() =>
            journal.AddManualAsync(draft with { CityId = 9999, Tags = ["Не сохранить"] }, token));
        Assert.DoesNotContain("Не сохранить", await store.ListTagsAsync(token));
        Assert.Equal(2, (await store.ListAsync(new(), token)).Count);

        await journal.EditAsync(first.Id, draft with { Tags = ["Утро"] }, token);
        var edited = Assert.IsType<JournalEntry>(await store.FindAsync(first.Id, token));
        Assert.Equal(["Утро"], edited.Observation.Data.Tags);
        await store.DeleteAsync(first.Id, token);
        var remaining = Assert.Single(await store.ListAsync(new(), token)).Observation;
        Assert.Equal(second.Id, remaining.Id);
        Assert.Contains("Мороз", remaining.Data.Tags);
    }

    [Fact]
    public async Task LocalDateBoundariesCombineWithAllOtherFilters()
    {
        var token = TestContext.Current.CancellationToken;
        using var factory = CreateFactory();
        var store = new SqliteObservationStore(factory, TimeProvider.System);
        var date = new DateTime(2026, 12, 1);
        var zone = TimeZoneInfo.CreateCustomTimeZone("UTC+3", TimeSpan.FromHours(3), "UTC+3", "UTC+3");
        var localMidnight = new DateTimeOffset(date, zone.BaseUtcOffset);
        var draft = new ObservationDraft(3, localMidnight.ToOffset(TimeSpan.FromHours(10)), new(0, null, null),
            "Контрольный замер", ["Мороз"]);
        var first = new Observation(Guid.NewGuid(), ObservationSource.Manual, draft);
        var last = new Observation(Guid.NewGuid(), ObservationSource.Manual,
            draft with { ObservedAt = localMidnight.AddDays(1).AddTicks(-1).ToOffset(TimeSpan.FromHours(-5)) });
        await store.InsertAsync(first, token);
        await store.InsertAsync(last, token);
        await store.InsertAsync(first with { Id = Guid.NewGuid(), Data = draft with { ObservedAt = localMidnight.AddTicks(-1) } }, token);
        await store.InsertAsync(first with { Id = Guid.NewGuid(), Data = draft with { ObservedAt = localMidnight.AddDays(1) } }, token);
        await store.InsertAsync(first with { Id = Guid.NewGuid(), Data = draft with { CityId = 1 } }, token);
        await store.InsertAsync(first with { Id = Guid.NewGuid(), Data = draft with { Tags = ["Вечер"] } }, token);
        await store.InsertAsync(first with { Id = Guid.NewGuid(), Data = draft with { Note = "" } }, token);
        await store.InsertAsync(first with { Id = Guid.NewGuid(), Source = ObservationSource.OpenMeteo }, token);

        var filter = ObservationFilter.ForLocalDates("кОнТр", 3, ObservationSource.Manual, " мороз ", date, date, zone);
        var matches = await store.ListAsync(filter, token);
        Assert.Equal([last.Id, first.Id], matches.Select(entry => entry.Observation.Id));
        foreach (var query in new[] { "КАЗАН", "татар", "морОЗ" })
        {
            var search = await store.ListAsync(new(Search: query), token);
            Assert.Contains(search, entry => entry.Observation.Id == first.Id);
        }
    }

    [WpfFact]
    public async Task JournalGroupsByCityAndCalculatesStatisticsForTheCurrentSelection()
    {
        var token = TestContext.Current.CancellationToken;
        using var factory = CreateFactory();
        var catalog = new SqliteCityCatalog(factory);
        await catalog.AddAsync([new("Мирный", "Республика Саха", 62.5, 113.9),
            new("Мирный", "Архангельская область", 62.7, 40.3)], token);
        var cities = await catalog.SearchAsync("мирный", token);
        Assert.Equal(2, cities.Count);
        var store = new SqliteObservationStore(factory, TimeProvider.System);
        var journal = new ObservationJournal(store);
        var now = new DateTimeOffset(2026, 12, 1, 15, 30, 0, TimeSpan.FromHours(3));
        var firstDraft = new ObservationDraft(cities[0].Id, now, new(0, null, null), "Утро", []);
        await journal.AddManualAsync(firstDraft, token);
        await journal.AddManualAsync(firstDraft with { ObservedAt = now.AddHours(1), Measurements = new(10, null, null) }, token);
        await journal.AddManualAsync(firstDraft with { CityId = cities[1].Id, ObservedAt = now.AddHours(2), Measurements = new(null, 85, null) }, token);

        var view = new JournalViewModel(store, catalog, TimeProvider.System, new(new(store, TimeProvider.System)));
        await view.LoadAsync();
        Assert.Equal(3, view.Count);
        Assert.Equal(5, view.AverageTemperature);
        view.GroupByCity = true;
        var groups = Assert.IsType<CollectionViewGroup[]>(view.EntriesView.Groups?.Cast<CollectionViewGroup>().ToArray());
        Assert.Equal(2, groups.Length);
        var firstGroup = Assert.Single(groups, group => ((JournalCityGroup)group.Name!).Id == cities[0].Id);
        Assert.Equal([now.AddHours(1).UtcTicks, now.UtcTicks], firstGroup.Items.Cast<JournalRow>().Select(row => row.ObservedAtUtcTicks));
        view.OldestFirst = true;
        firstGroup = Assert.Single(view.EntriesView.Groups!.Cast<CollectionViewGroup>(),
            group => ((JournalCityGroup)group.Name!).Id == cities[0].Id);
        Assert.Equal([now.UtcTicks, now.AddHours(1).UtcTicks], firstGroup.Items.Cast<JournalRow>().Select(row => row.ObservedAtUtcTicks));

        var firstId = Assert.Single(view.Entries, row => row.ObservedAtUtcTicks == now.UtcTicks).Observation.Id;
        await journal.EditAsync(firstId, firstDraft with { Measurements = new(-5, null, null) }, token);
        await view.RefreshAsync();
        Assert.Equal(3, view.Count);
        Assert.Equal(2.5, view.AverageTemperature);
        await view.DeleteAsync(firstId);
        Assert.Equal(2, view.Count);
        Assert.Equal(10, view.AverageTemperature);
        view.SearchText = "нет такой записи";
        await view.RefreshAsync();
        Assert.Equal(0, view.Count);
        Assert.Equal("Нет данных", view.DisplayAverageTemperature);
    }

    [Fact]
    public async Task ChartIncludesBothSourcesAndPreservesMeasurementsWithinTheSameDay()
    {
        var token = TestContext.Current.CancellationToken;
        using var factory = CreateFactory();
        var store = new SqliteObservationStore(factory, TimeProvider.System);
        var journal = new ObservationJournal(store);
        var time = new DateTimeOffset(2026, 12, 1, 8, 15, 23, TimeSpan.Zero);
        var later = time.AddHours(10);
        await journal.AddManualAsync(new(3, time, new(-5, 0, null), "Утро", ["Мороз"]), token);
        await journal.SaveWeatherAsync(3, later, new(-2, null, 2), token);
        await journal.AddManualAsync(new(2, time, new(80, 50, null), "", []), token);
        var chart = new ObservationChartQuery(store, new FakeTimeProvider(later));

        var temperature = await chart.LoadAsync(3, 7, ObservationMetric.Temperature, token);
        Assert.Equal([new(time, -5), new(later, -2)], temperature.Points);
        var humidity = await chart.LoadAsync(3, 7, ObservationMetric.Humidity, token);
        Assert.Equal(new ObservationChartPoint(time, 0), Assert.Single(humidity.Points));
        var wind = await chart.LoadAsync(3, 7, ObservationMetric.WindSpeed, token);
        Assert.Equal(new ObservationChartPoint(later, 2), Assert.Single(wind.Points));
    }

    [Theory]
    [InlineData(7)]
    [InlineData(30)]
    [InlineData(90)]
    public async Task ChartPeriodUsesLocalMidnightsAcrossTheChangeToDaylightSavingTime(int days)
    {
        var token = TestContext.Current.CancellationToken;
        using var factory = CreateFactory();
        var store = new SqliteObservationStore(factory, TimeProvider.System);
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.Zero));
        clock.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time"));
        var start = new DateTimeOffset(2026, 3, 10, 0, 0, 0, TimeSpan.FromHours(-5)).AddDays(1 - days);
        var end = new DateTimeOffset(2026, 3, 11, 0, 0, 0, TimeSpan.FromHours(-4));
        var journal = new ObservationJournal(store);
        foreach (var (time, value) in new[] { (start.AddTicks(-1), 1), (start, 2), (end.AddTicks(-1), 3), (end, 4) })
        {
            await journal.AddManualAsync(new(3, time.ToUniversalTime(), new(value, null, null), "", []), token);
        }

        var data = await new ObservationChartQuery(store, clock).LoadAsync(3, days, ObservationMetric.Temperature, token);
        Assert.Equal(start.UtcTicks, data.FromUtcTicks);
        Assert.Equal(end.UtcTicks, data.UntilUtcTicks);
        Assert.Equal([2d, 3d], data.Points.Select(point => point.Value));
    }

    public void Dispose() => _directory.Delete(recursive: true);

    private DatabaseFactory CreateFactory() => new(Path.Combine(_directory.FullName, "weatherstation.db"));
}
