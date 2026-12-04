using Microsoft.Extensions.Time.Testing;
using WeatherStation.Cities.Application;
using WeatherStation.Cities.Domain;
using WeatherStation.Observations.Application;
using WeatherStation.Observations.Domain;
using WeatherStation.Observations.Presentation;
using Xunit;

namespace WeatherStation.Tests;

public sealed class ObservationEditorTests
{
    [Fact]
    public async Task AnOfflineFormKeepsInvalidInputAndCanRetryAStorageFailure()
    {
        var store = new TestObservationStore();
        var catalog = new TestCatalog();
        var editor = new ObservationEditorViewModel(new ObservationJournal(store), catalog, TimeProvider.System, null);
        await editor.InitializeAsync();
        editor.SelectedCity = Assert.Single(editor.Cities);
        editor.DateText = "31.11.2026";
        editor.Temperature = "-2,5";
        editor.Note = "Вечер";
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.Contains("дату", editor.Error, StringComparison.Ordinal);
        Assert.Equal("31.11.2026", editor.DateText);
        Assert.Null(store.Observation);

        editor.DateText = "01.12.2026";
        editor.TimeText = "15:30";
        store.BeforeInsert = _ => Task.FromException(new ObservationException("База недоступна."));
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.False(editor.Saved);
        Assert.Equal("База недоступна.", editor.Error);
        Assert.Equal("Вечер", editor.Note);
        Assert.Equal("-2,5", editor.Temperature);
        Assert.Null(store.Observation);

        store.BeforeInsert = null;
        await editor.SaveCommand.ExecuteAsync(null);
        var saved = Assert.IsType<Observation>(store.Observation);
        Assert.True(editor.Saved);
        Assert.Equal(-2.5, saved.Data.Measurements.Temperature);
        Assert.Equal(new DateTime(2026, 12, 1, 15, 30, 0), saved.Data.ObservedAt.DateTime);
    }

    [Fact]
    public async Task EditingUsesSeparateInputAndOpenMeteoMeasurementsAreReadOnly()
    {
        var store = new TestObservationStore();
        var journal = new ObservationJournal(store);
        await journal.SaveWeatherAsync(3, DateTimeOffset.UnixEpoch, new(5, null, null), TestContext.Current.CancellationToken);
        var saved = Assert.IsType<Observation>(store.Observation);
        var row = new JournalRow(new JournalEntry(saved, "Казань", "Татарстан"));
        var editor = new ObservationEditorViewModel(journal, new TestCatalog(), TimeProvider.System, row)
        {
            Note = "Утро",
            Temperature = "55"
        };
        await editor.InitializeAsync();
        editor.TagText = " Мороз ";
        editor.AddTagCommand.Execute(null);
        editor.TagText = "мороз";
        editor.AddTagCommand.Execute(null);
        editor.TagText = "Вечер";
        editor.AddTagCommand.Execute(null);
        editor.RemoveTagCommand.Execute("Вечер");

        Assert.False(editor.CanChangeMeasurement);
        Assert.Same(saved, store.Observation);
        await editor.SaveCommand.ExecuteAsync(null);
        var updated = Assert.IsType<Observation>(store.Observation);
        Assert.Equal("Утро", updated.Data.Note);
        Assert.Equal(5, updated.Data.Measurements.Temperature);
        Assert.Equal(["Мороз"], updated.Data.Tags);
    }

    [Theory]
    [InlineData("11:30:00", false)]
    [InlineData("11:30", false)]
    [InlineData("11:45", true)]
    public async Task EditingAManualObservationChangesItsTimestampOnlyWhenTimeChanges(string timeText, bool timeChanged)
    {
        var store = new TestObservationStore();
        var journal = new ObservationJournal(store);
        var observedAt = new DateTimeOffset(2026, 12, 4, 18, 30, 0, TimeSpan.FromHours(10)).AddMilliseconds(500);
        await journal.AddManualAsync(new(3, observedAt, new(5, null, null), "", []), TestContext.Current.CancellationToken);
        var observation = Assert.IsType<Observation>(store.Observation);
        var row = new JournalRow(new JournalEntry(observation, "Казань", "Татарстан"));
        var clock = new FakeTimeProvider();
        clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("Test +03:00", TimeSpan.FromHours(3), "UTC+03", "UTC+03"));
        var editor = new ObservationEditorViewModel(journal, new TestCatalog(), clock, row);
        await editor.InitializeAsync();
        Assert.Equal("11:30:00", editor.TimeText);
        editor.Note = "Моя правка";
        editor.TimeText = timeText;

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.True(editor.Saved);
        var updated = Assert.IsType<Observation>(store.Observation);
        var expected = timeChanged ? new DateTimeOffset(2026, 12, 4, 11, 45, 0, TimeSpan.FromHours(3)) : observedAt;
        Assert.True(expected.EqualsExact(updated.Data.ObservedAt));
        Assert.Equal("Моя правка", updated.Data.Note);
    }

    private sealed class TestCatalog : ICityCatalog
    {
        public Task<IReadOnlyList<City>> SearchAsync(string query, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<City>>([new(3, "Казань", "Татарстан", 55.8, 49.1)]);

        public Task<int> AddAsync(IReadOnlyList<CityCandidate> cities, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
