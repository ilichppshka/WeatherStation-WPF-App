using System.IO;
using Microsoft.EntityFrameworkCore;
using WeatherStation.Cities.Domain;
using WeatherStation.Core.Persistence;
using WeatherStation.Observations.Application;
using WeatherStation.Observations.Domain;
using WeatherStation.Observations.Infrastructure;
using WeatherStation.Sensors.Domain;
using WeatherStation.Weather.Application;
using WeatherStation.Weather.Presentation;
using Xunit;

namespace WeatherStation.Tests;

public sealed class SaveWeatherObservationTests
{
    private static readonly City Kazan = new(3, "Казань", "Татарстан", 55.8, 49.1);
    private static readonly City Moscow = new(1, "Москва", "Москва", 55.75, 37.6);
    private static readonly DateTimeOffset MeasurementTime = new(2026, 12, 1, 14, 30, 0, TimeSpan.FromHours(3));

    [Fact]
    public async Task CachedMeasurementCanBeSavedAfterARefreshAndAStorageFailure()
    {
        var client = new TestClient();
        using var session = new WeatherSession(client, TimeProvider.System);
        var store = new TestObservationStore
        {
            BeforeInsert = _ => Task.FromException(new ObservationException("База недоступна."))
        };
        var view = new WeatherViewModel(session, new ObservationJournal(store));
        Assert.False(view.SaveObservationCommand.CanExecute(null));
        await session.SelectAsync(Kazan);
        client.Fail = true;
        await session.RefreshAsync();
        Assert.True(view.HasError);
        Assert.True(view.SaveObservationCommand.CanExecute(null));

        await view.SaveObservationCommand.ExecuteAsync(null);
        Assert.Equal("База недоступна.", view.ObservationError);
        Assert.Null(store.Observation);
        Assert.Equal("5 °C", view.Temperature);

        store.BeforeInsert = null;
        await view.SaveObservationCommand.ExecuteAsync(null);
        var saved = Assert.IsType<Observation>(store.Observation);
        Assert.True(MeasurementTime.EqualsExact(saved.Data.ObservedAt));
        Assert.Equal(new WeatherMeasurements(5, null, 2), saved.Data.Measurements);
        Assert.Equal(ObservationSource.OpenMeteo, saved.Source);
        Assert.Null(view.ObservationError);
        Assert.Contains("Казань", view.ObservationStatus, StringComparison.Ordinal);
        Assert.Equal(2, client.LoadCount);
    }

    [Fact]
    public async Task ACitySwitchDoesNotChangeTheMeasurementBeingSaved()
    {
        using var session = new WeatherSession(new TestClient(), TimeProvider.System);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var store = new TestObservationStore { BeforeInsert = _ => release.Task };
        var view = new WeatherViewModel(session, new ObservationJournal(store));
        await session.SelectAsync(Kazan);

        var save = view.SaveObservationCommand.ExecuteAsync(null);
        Assert.False(view.SaveObservationCommand.CanExecute(null));
        await session.SelectAsync(Moscow);
        release.SetResult();
        await save;

        var saved = Assert.IsType<Observation>(store.Observation);
        Assert.Equal(Kazan.Id, saved.Data.CityId);
        Assert.True(MeasurementTime.EqualsExact(saved.Data.ObservedAt));
        Assert.StartsWith("Москва", view.CityName);
        Assert.Equal("8 °C", view.Temperature);
    }

    [Fact]
    public async Task NoMeasurementsDisablesSave()
    {
        using var session = new WeatherSession(new TestClient { HasMeasurements = false }, TimeProvider.System);
        var view = new WeatherViewModel(session, new ObservationJournal(new TestObservationStore()));
        await session.SelectAsync(Kazan);
        Assert.True(view.HasWeather);
        Assert.False(view.SaveObservationCommand.CanExecute(null));
    }

    [Fact]
    public async Task RefreshChecksNoThresholdsUntilCurrentWeatherIsSaved()
    {
        var token = TestContext.Current.CancellationToken;
        var directory = Directory.CreateTempSubdirectory("weatherstation-weather-alerts-");
        try
        {
            using var factory = new DatabaseFactory(Path.Combine(directory.FullName, "weatherstation.db"));
            await using var database = await factory.OpenAsync(token);
            database.Sensors.Add(new SensorRow
            {
                CityId = Kazan.Id,
                Metric = ObservationMetric.Temperature,
                Direction = ThresholdDirection.AtMost,
                ThresholdValue = 5,
            });
            await database.SaveChangesAsync(token);
            using var session = new WeatherSession(new TestClient(), TimeProvider.System);
            var journal = new ObservationJournal(new SqliteObservationStore(factory, TimeProvider.System));
            var view = new WeatherViewModel(session, journal);

            await session.SelectAsync(Kazan);
            await session.RefreshAsync();
            Assert.Empty(await database.Alerts.ToListAsync(token));
            await view.SaveObservationCommand.ExecuteAsync(null);

            Assert.Null(view.ObservationError);
            var observation = await database.Observations.SingleAsync(token);
            Assert.Equal((int)ObservationSource.OpenMeteo, observation.Source);
            var alert = await database.Alerts.SingleAsync(token);
            Assert.Equal(observation.Id, alert.ObservationId);
            Assert.Equal(5, alert.Measurement);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private sealed class TestClient : IWeatherClient
    {
        public bool Fail { get; set; }
        public bool HasMeasurements { get; init; } = true;
        public int LoadCount { get; private set; }

        public Task<WeatherForecast> LoadAsync(City city, CancellationToken cancellationToken)
        {
            LoadCount++;
            if (Fail)
            {
                return Task.FromException<WeatherForecast>(new WeatherLoadException("Обновление не удалось."));
            }

            var measuredAt = city == Kazan ? MeasurementTime : MeasurementTime.AddMinutes(15);
            var temperature = city == Kazan ? 5 : 8;
            return Task.FromResult(new WeatherForecast(measuredAt, "Europe/Moscow",
                HasMeasurements ? temperature : null, null, HasMeasurements ? 2 : null, "Ясно", []));
        }
    }
}
