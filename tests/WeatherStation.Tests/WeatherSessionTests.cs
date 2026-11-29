using System.Windows.Threading;
using Microsoft.Extensions.Time.Testing;
using WeatherStation.Cities.Domain;
using WeatherStation.Weather.Application;
using Xunit;

namespace WeatherStation.Tests;

public sealed class WeatherSessionTests
{
    private static readonly City Moscow = new(1, "Москва", "Москва", 55.8, 37.6);
    private static readonly City Kazan = new(2, "Казань", "Республика Татарстан", 55.8, 49.1);

    [Fact]
    public async Task FailedAndCancelledRefreshesKeepLastSuccessfulUpdate()
    {
        var client = new PendingWeatherClient();
        using var session = new WeatherSession(client, TimeProvider.System);
        var selection = session.SelectAsync(Moscow);
        var first = CreateForecast(2);
        client.Calls[0].Completion.SetResult(first);
        await selection;
        var snapshot = Assert.IsType<WeatherSnapshot>(session.Snapshot);

        var refresh = session.RefreshAsync();
        client.Calls[1].Completion.SetException(new WeatherLoadException("Сеть недоступна"));
        await refresh;
        Assert.Equal("Сеть недоступна", session.Error);
        Assert.Same(snapshot, session.Snapshot);

        var cancelled = session.RefreshAsync();
        session.Cancel();
        Assert.True(client.Calls[2].Token.IsCancellationRequested);
        client.Calls[2].Completion.SetCanceled(client.Calls[2].Token);
        await cancelled;
        Assert.False(session.IsLoading);
        Assert.Same(snapshot, session.Snapshot);

        var retry = session.RefreshAsync();
        client.Calls[3].Completion.SetResult(CreateForecast(5));
        await retry;
        Assert.Equal(5, session.Snapshot?.Forecast.Temperature);
        Assert.Null(session.Error);
    }

    [Fact]
    public async Task LateResponseDoesNotReplaceTheForecastForNewCity()
    {
        var client = new PendingWeatherClient();
        using var session = new WeatherSession(client, TimeProvider.System);
        var first = session.SelectAsync(Moscow);
        var second = session.SelectAsync(Kazan);

        Assert.True(client.Calls[0].Token.IsCancellationRequested);
        Assert.Null(session.Snapshot);
        client.Calls[1].Completion.SetResult(CreateForecast(9));
        await second;
        client.Calls[0].Completion.SetResult(CreateForecast(2));
        await first;

        Assert.Equal(Kazan, session.City);
        Assert.Equal(9, session.Snapshot?.Forecast.Temperature);
    }

    [WpfFact]
    public async Task AutoRefreshWaitsForCityAndDoesNotOverlapManualRefresh()
    {
        var clock = new FakeTimeProvider();
        var client = new PendingWeatherClient();
        using var session = new WeatherSession(client, clock);

        session.SetAutoRefresh(true);
        clock.Advance(TimeSpan.FromHours(1));
        Assert.Empty(client.Calls);

        var first = session.SelectAsync(Moscow);
        Assert.Single(client.Calls).Completion.SetResult(CreateForecast(2));
        await first;
        clock.Advance(TimeSpan.FromMinutes(29));
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.Single(client.Calls);

        var manual = session.RefreshAsync();
        clock.Advance(TimeSpan.FromMinutes(1));
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.Equal(2, client.Calls.Count);
        client.Calls[1].Completion.SetResult(CreateForecast(3));
        await manual;

        clock.Advance(TimeSpan.FromMinutes(30));
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.Equal(3, client.Calls.Count);
        session.SetAutoRefresh(false);
        client.Calls[2].Completion.SetResult(CreateForecast(4));
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.Equal(4, session.Snapshot?.Forecast.Temperature);

        clock.Advance(TimeSpan.FromHours(1));
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.Equal(3, client.Calls.Count);
    }

    private static WeatherForecast CreateForecast(double temperature) =>
        new(DateTimeOffset.UnixEpoch, "Europe/Moscow", temperature, 60, 2, "Ясно", []);

    private sealed class PendingWeatherClient : IWeatherClient
    {
        public List<(CancellationToken Token, TaskCompletionSource<WeatherForecast> Completion)> Calls { get; } = [];

        public Task<WeatherForecast> LoadAsync(City city, CancellationToken cancellationToken)
        {
            var completion = new TaskCompletionSource<WeatherForecast>(TaskCreationOptions.RunContinuationsAsynchronously);
            Calls.Add((cancellationToken, completion));
            return completion.Task;
        }
    }
}
