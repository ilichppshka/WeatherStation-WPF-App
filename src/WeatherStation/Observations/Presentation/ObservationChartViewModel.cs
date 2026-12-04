using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WeatherStation.Observations.Application;
using WeatherStation.Observations.Domain;

namespace WeatherStation.Observations.Presentation;

internal sealed partial class ObservationChartViewModel(ObservationChartQuery query) : ObservableObject
{
    private static readonly FilterOption<int> Week = new(7, "7 дней");
    private static readonly ChartMetricOption Temperature =
        new(ObservationMetric.Temperature, "Температура", "°C", "температуры");
    private CancellationTokenSource? _request;

    public IReadOnlyList<FilterOption<int>> PeriodOptions { get; } = [Week, new(30, "30 дней"), new(90, "90 дней")];
    public IReadOnlyList<ChartMetricOption> MetricOptions { get; } =
        [Temperature, new(ObservationMetric.Humidity, "Влажность", "%", "влажности"),
            new(ObservationMetric.WindSpeed, "Скорость ветра", "м/с", "скорости ветра")];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCity), nameof(Status))]
    public partial int? CityId { get; private set; }

    [ObservableProperty]
    public partial FilterOption<int> Period { get; set; } = Week;

    [ObservableProperty]
    public partial ChartMetricOption Metric { get; set; } = Temperature;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPoints), nameof(Status))]
    public partial ObservationChartData? Data { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status))]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError), nameof(Status))]
    public partial string? Error { get; private set; }

    internal Task Loading { get; private set; } = Task.CompletedTask;
    public bool HasCity => CityId.HasValue;
    public bool HasPoints => Data is { Points.Count: > 0 };
    public bool HasError => Error is not null;
    public string? Status => Error ?? (IsLoading ? "Загрузка графика…" : !HasCity ? "Выберите город."
        : HasPoints ? null : $"За выбранный период нет замеров {Metric.DisplayName}.");

    partial void OnPeriodChanged(FilterOption<int> value) => Loading = ReloadAsync();
    partial void OnMetricChanged(ChartMetricOption value) => Loading = ReloadAsync();

    public Task ShowAsync(int? cityId)
    {
        CityId = cityId;
        return Loading = ReloadAsync();
    }

    public void Hide() => _request?.Cancel();

    [RelayCommand]
    private async Task ReloadAsync()
    {
        _request?.Cancel();
        _request = null;
        Error = null;
        Data = null;
        if (CityId is not { } cityId)
        {
            IsLoading = false;
            return;
        }

        using var request = new CancellationTokenSource();
        _request = request;
        IsLoading = true;
        try
        {
            var data = await query.LoadAsync(cityId, Period.Value, Metric.Value, request.Token);
            if (_request == request && !request.IsCancellationRequested)
            {
                Data = data;
            }
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
        }
        catch (ObservationException exception)
        {
            if (_request == request && !request.IsCancellationRequested)
            {
                Error = exception.Message;
            }
        }
        finally
        {
            if (_request == request)
            {
                _request = null;
                IsLoading = false;
            }
        }
    }
}

internal sealed record ChartMetricOption(ObservationMetric Value, string Label, string Unit, string DisplayName);
