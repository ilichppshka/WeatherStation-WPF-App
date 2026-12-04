using CommunityToolkit.Mvvm.ComponentModel;
using WeatherStation.Cities.Application;
using WeatherStation.Sensors.Application;

namespace WeatherStation.Sensors.Presentation;

internal sealed partial class SensorsViewModel(ISensorStore store, ICityCatalog cities) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status))]
    public partial IReadOnlyList<SensorListItem> Items { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    public partial SensorListItem? Selected { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInteract), nameof(Status))]
    public partial bool IsBusy { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status))]
    public partial string? Error { get; private set; }

    public bool HasSelection => Selected is not null;
    public bool CanInteract => !IsBusy;
    public string? Status => Error ?? (IsBusy ? "Загрузка…" : Items.Count == 0 ? "Датчиков пока нет." : null);

    public async Task LoadAsync()
    {
        IsBusy = true;
        Error = null;
        try
        {
            var selectedKey = Selected?.Entry.Key;
            Items = [.. (await store.ListSensorsAsync()).Select(entry => new SensorListItem(entry))];
            Selected = Items.FirstOrDefault(item => item.Entry.Key == selectedKey);
        }
        catch (SensorException exception)
        {
            Error = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task<SensorEditorViewModel?> CreateEditorAsync(SensorEntry? entry)
    {
        IsBusy = true;
        Error = null;
        try
        {
            return new SensorEditorViewModel(store, await cities.SearchAsync(""), entry);
        }
        catch (CityCatalogException exception)
        {
            Error = exception.Message;
            return null;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task DeleteAsync(SensorKey key)
    {
        IsBusy = true;
        Error = null;
        try
        {
            await store.DeleteAsync(key);
            await LoadAsync();
        }
        catch (SensorException exception)
        {
            Error = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}

internal sealed record SensorListItem(SensorEntry Entry)
{
    public string City => Entry.CityLabel;
    public string Metric => SensorMetricOption.For(Entry.Key.Metric).Label;
    public string Threshold => Entry.Threshold is { } threshold
        ? SensorConditionOption.Describe(threshold, SensorMetricOption.For(Entry.Key.Metric)) : "Без порога";
}
