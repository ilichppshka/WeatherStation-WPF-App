using WeatherStation.Observations.Application;
using WeatherStation.Observations.Domain;
using Xunit;

namespace WeatherStation.Tests;

public sealed class ObservationJournalTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-7)]
    public async Task ManualEntryAcceptsOneMeasurement(double temperature)
    {
        var store = new TestObservationStore();
        await new ObservationJournal(store).AddManualAsync(Draft(new(temperature, null, null)), TestContext.Current.CancellationToken);

        var saved = Assert.IsType<Observation>(store.Observation);
        Assert.NotEqual(Guid.Empty, saved.Id);
        Assert.Equal(ObservationSource.Manual, saved.Source);
        Assert.Equal(new WeatherMeasurements(temperature, null, null), saved.Data.Measurements);
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData(double.NaN, 55d, 1d)]
    [InlineData(double.PositiveInfinity, null, null)]
    [InlineData(5d, -1d, null)]
    [InlineData(5d, 101d, null)]
    [InlineData(5d, null, -1d)]
    public async Task InvalidMeasurementsAreRejected(double? temperature, double? humidity, double? windSpeed)
    {
        var store = new TestObservationStore();
        await Assert.ThrowsAsync<ObservationException>(async () =>
            await new ObservationJournal(store).AddManualAsync(Draft(new(temperature, humidity, windSpeed)), TestContext.Current.CancellationToken));
        Assert.Null(store.Observation);
    }

    [Fact]
    public async Task WeatherEntryKeepsItsOriginalMeasurementWhenEdited()
    {
        var token = TestContext.Current.CancellationToken;
        var store = new TestObservationStore();
        var journal = new ObservationJournal(store);
        await journal.SaveWeatherAsync(3, DateTimeOffset.UnixEpoch, new(5, null, 2), token);
        var original = Assert.IsType<Observation>(store.Observation);

        await journal.EditAsync(original.Id, new(1, DateTimeOffset.UnixEpoch.AddDays(1), new(12, 70, 5), "Заметка", ["Утро"]), token);

        var updated = Assert.IsType<Observation>(store.Observation);
        Assert.Equal(original.Id, updated.Id);
        Assert.Equal(ObservationSource.OpenMeteo, updated.Source);
        Assert.Equal(original.Data.CityId, updated.Data.CityId);
        Assert.Equal(original.Data.ObservedAt, updated.Data.ObservedAt);
        Assert.Equal(original.Data.Measurements, updated.Data.Measurements);
        Assert.Equal("Заметка", updated.Data.Note);
        Assert.Equal(["Утро"], updated.Data.Tags);
    }

    private static ObservationDraft Draft(WeatherMeasurements measurements) => new(3, DateTimeOffset.UnixEpoch, measurements, "", []);
}

internal sealed class TestObservationStore : IObservationStore
{
    public Observation? Observation { get; private set; }
    public Func<Observation, Task>? BeforeInsert { get; set; }
    public Func<ObservationFilter, CancellationToken, Task<IReadOnlyList<JournalEntry>>>? Read { get; set; }

    public Task<IReadOnlyList<JournalEntry>> ListAsync(ObservationFilter filter, CancellationToken cancellationToken = default) =>
        Read?.Invoke(filter, cancellationToken)
        ?? Task.FromResult<IReadOnlyList<JournalEntry>>(Observation is { } observation ? [new(observation, "Казань", "Татарстан")] : []);

    public Task<IReadOnlyList<string>> ListTagsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<string>>(Observation?.Data.Tags ?? []);

    public Task<JournalEntry?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Observation is { } observation && observation.Id == id ? new JournalEntry(observation, "Казань", "Татарстан") : null);

    public async Task InsertAsync(Observation observation, CancellationToken cancellationToken = default)
    {
        if (BeforeInsert is { } beforeInsert)
        {
            await beforeInsert(observation);
        }

        Observation = observation;
    }

    public Task UpdateAsync(Observation observation, CancellationToken cancellationToken = default)
    {
        Observation = observation;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        Observation = null;
        return Task.CompletedTask;
    }
}
