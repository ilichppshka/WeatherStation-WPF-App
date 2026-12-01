using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WeatherStation.Observations.Application;
using WeatherStation.Observations.Domain;
using WeatherStation.Weather.Application;

namespace WeatherStation.Weather.Presentation;

internal sealed partial class WeatherViewModel : ObservableObject
{
    private readonly WeatherSession _session;
    private readonly ObservationJournal _journal;

    public WeatherViewModel(WeatherSession session, ObservationJournal journal)
    {
        _session = session;
        _journal = journal;
        _session.Changed += OnWeatherChanged;
    }

    public string? CityName => _session.City?.DisplayName;
    public bool HasCity => _session.City is not null;
    public bool NeedsCity => !HasCity;
    public bool HasWeather => _session.Snapshot is not null;
    public bool IsLoading => _session.IsLoading;
    public string? Error => _session.Error;
    public bool HasError => Error is not null;
    public string? Conditions => _session.Snapshot?.Forecast.Conditions;
    public string Temperature => FormatValue(_session.Snapshot?.Forecast.Temperature, "°C");
    public string Humidity => FormatValue(_session.Snapshot?.Forecast.Humidity, "%");
    public string WindSpeed => FormatValue(_session.Snapshot?.Forecast.WindSpeed, "м/с");
    public IReadOnlyList<ForecastDayDisplay> Days => _session.Snapshot?.Forecast.Days
        .Select(day => new ForecastDayDisplay(day)).ToArray() ?? [];

    public string? UpdatedAt => _session.Snapshot is { } snapshot
        ? $"Обновлено в {snapshot.UpdatedAt.ToOffset(snapshot.Forecast.ObservedAt.Offset).ToString("dd.MM HH:mm", RussianCulture)} (время города)"
        : null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasObservationStatus))]
    public partial string? ObservationStatus { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasObservationError))]
    public partial string? ObservationError { get; private set; }

    public bool HasObservationStatus => ObservationStatus is not null;
    public bool HasObservationError => ObservationError is not null;

    [RelayCommand(AllowConcurrentExecutions = true, CanExecute = nameof(CanRefresh))]
    private Task RefreshAsync() => _session.RefreshAsync();

    [RelayCommand(CanExecute = nameof(IsLoading))]
    private void Cancel() => _session.Cancel();

    [RelayCommand(CanExecute = nameof(CanSaveObservation))]
    private async Task SaveObservationAsync()
    {
        if (_session.City is not { } city || _session.Snapshot?.Forecast is not { } forecast
            || GetMeasurements(forecast) is not { HasValue: true } measurements)
        {
            return;
        }

        ObservationStatus = null;
        ObservationError = null;
        try
        {
            await _journal.SaveWeatherAsync(city.Id, forecast.ObservedAt, measurements);
            ObservationStatus = $"Наблюдение сохранено · {city.Name}";
        }
        catch (ObservationException exception)
        {
            ObservationError = exception.Message;
        }
    }

    private bool CanSaveObservation() => _session.Snapshot?.Forecast is { } forecast && GetMeasurements(forecast).HasValue;

    private static WeatherMeasurements GetMeasurements(WeatherForecast forecast) =>
        new(forecast.Temperature, forecast.Humidity, forecast.WindSpeed);

    private bool CanRefresh() => HasCity && !IsLoading;

    private void OnWeatherChanged()
    {
        OnPropertyChanged(string.Empty);
        RefreshCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        SaveObservationCommand.NotifyCanExecuteChanged();
    }

    internal static CultureInfo RussianCulture { get; } = CultureInfo.GetCultureInfo("ru-RU");

    internal static string FormatValue(double? value, string unit) =>
        value is { } number ? $"{number.ToString("0.#", RussianCulture)} {unit}" : "Нет данных";
}

internal sealed class ForecastDayDisplay(ForecastDay day)
{
    public string Date => day.Date.ToString("ddd, dd.MM", WeatherViewModel.RussianCulture);
    public string Minimum => WeatherViewModel.FormatValue(day.Minimum, "°C");
    public string Maximum => WeatherViewModel.FormatValue(day.Maximum, "°C");
    public string Conditions => day.Conditions;
    public string Precipitation => WeatherViewModel.FormatValue(day.PrecipitationProbability, "%");
}
