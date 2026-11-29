using WeatherStation.Cities.Domain;

namespace WeatherStation.Weather.Application;

internal sealed class WeatherSession(IWeatherClient client, TimeProvider clock) : IDisposable
{
    private readonly Dictionary<int, WeatherSnapshot> _snapshots = [];
    private CancellationTokenSource? _request;
    private PeriodicTimer? _timer;
    private bool _autoRefresh;

    public event Action? Changed;

    public City? City { get; private set; }
    public WeatherSnapshot? Snapshot => City is { } city ? _snapshots.GetValueOrDefault(city.Id) : null;
    public string? Error { get; private set; }
    public bool IsLoading => _request is not null;

    public Task SelectAsync(City city)
    {
        if (City?.Id == city.Id)
        {
            return Task.CompletedTask;
        }

        CancelRequest();
        City = city;
        ResetTimer();
        return RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        if (City is not { } city || _request is not null)
        {
            return;
        }

        using var request = new CancellationTokenSource();
        _request = request;
        Error = null;
        Changed?.Invoke();

        try
        {
            var forecast = await client.LoadAsync(city, request.Token);
            if (_request == request)
            {
                _snapshots[city.Id] = new WeatherSnapshot(forecast, clock.GetUtcNow());
            }
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
        }
        catch (WeatherLoadException exception)
        {
            if (_request == request)
            {
                Error = exception.Message;
            }
        }
        finally
        {
            if (_request == request)
            {
                _request = null;
                Changed?.Invoke();
            }
        }
    }

    public void Cancel()
    {
        CancelRequest();
        Changed?.Invoke();
    }

    public void SetAutoRefresh(bool enabled)
    {
        if (_autoRefresh != enabled)
        {
            _autoRefresh = enabled;
            ResetTimer();
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
        CancelRequest();
    }

    private void ResetTimer()
    {
        _timer?.Dispose();
        _timer = _autoRefresh && City is not null ? new PeriodicTimer(TimeSpan.FromMinutes(30), clock) : null;
        if (_timer is { } timer)
        {
            _ = RefreshPeriodicallyAsync(timer);
        }
    }

    private async Task RefreshPeriodicallyAsync(PeriodicTimer timer)
    {
        while (await timer.WaitForNextTickAsync() && _timer == timer)
        {
            await RefreshAsync();
        }
    }

    private void CancelRequest()
    {
        var request = _request;
        _request = null;
        request?.Cancel();
    }
}

internal sealed record WeatherSnapshot(WeatherForecast Forecast, DateTimeOffset UpdatedAt);
