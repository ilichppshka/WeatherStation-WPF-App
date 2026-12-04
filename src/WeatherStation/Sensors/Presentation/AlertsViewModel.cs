using CommunityToolkit.Mvvm.ComponentModel;
using WeatherStation.Observations.Application;
using WeatherStation.Observations.Presentation;
using WeatherStation.Sensors.Application;

namespace WeatherStation.Sensors.Presentation;

internal sealed partial class AlertsViewModel(IAlertHistory history, JournalViewModel journal, TimeProvider clock) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status))]
    public partial IReadOnlyList<AlertListItem> Items { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status))]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status))]
    public partial string? Error { get; private set; }

    public string? Status => Error ?? (IsLoading ? "Загрузка…" : Items.Count == 0 ? "Предупреждений пока нет." : null);

    public async Task LoadAsync()
    {
        IsLoading = true;
        Error = null;
        try
        {
            var alerts = await history.ListAlertsAsync();
            Items = [.. alerts.Select(alert => new AlertListItem(alert, clock.LocalTimeZone))];
        }
        catch (SensorException exception)
        {
            Error = exception.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }

    public async Task<JournalRow?> FindObservationAsync(Guid observationId)
    {
        Error = null;
        try
        {
            if (await journal.FindDetailsAsync(observationId) is { } details)
            {
                return details;
            }

            await LoadAsync();
            Error ??= "Связанное наблюдение больше не существует.";
        }
        catch (ObservationException exception)
        {
            Error = exception.Message;
        }

        return null;
    }
}

internal sealed record AlertListItem(AlertEntry Entry, TimeZoneInfo TimeZone)
{
    private SensorMetricOption Metric => SensorMetricOption.For(Entry.Metric);

    public string City => Entry.CityLabel;
    public string Measurement => $"{Metric.Label} · {Metric.Format(Entry.Measurement)}";
    public string Condition => SensorConditionOption.Describe(Entry.Threshold, Metric);
    public string TriggeredAt => TimeZoneInfo.ConvertTime(Entry.TriggeredAt, TimeZone)
        .ToString("dd.MM.yyyy HH:mm:ss", SensorConditionOption.Culture);
}
