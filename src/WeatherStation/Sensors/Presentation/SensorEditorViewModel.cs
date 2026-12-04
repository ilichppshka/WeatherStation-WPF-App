using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WeatherStation.Cities.Domain;
using WeatherStation.Sensors.Application;
using WeatherStation.Sensors.Domain;

namespace WeatherStation.Sensors.Presentation;

internal sealed partial class SensorEditorViewModel : ObservableObject
{
    private readonly ISensorStore _store;

    public SensorEditorViewModel(ISensorStore store, IReadOnlyList<City> cities, SensorEntry? existing)
    {
        _store = store;
        Cities = cities;
        if (existing is not null)
        {
            Edit(existing);
        }
    }

    public IReadOnlyList<City> Cities { get; }
    public IReadOnlyList<SensorMetricOption> Metrics => SensorMetricOption.Options;
    public IReadOnlyList<SensorConditionOption> Conditions => SensorConditionOption.Options;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(CanChoosePair))]
    public partial SensorEntry? Existing { get; private set; }

    [ObservableProperty]
    public partial City? SelectedCity { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Unit))]
    public partial SensorMetricOption Metric { get; set; } = SensorMetricOption.Options[0];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasThreshold))]
    public partial SensorConditionOption Condition { get; set; } = SensorConditionOption.For(null);

    [ObservableProperty]
    public partial string ThresholdText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDuplicate))]
    [NotifyCanExecuteChangedFor(nameof(EditDuplicateCommand))]
    public partial SensorEntry? Duplicate { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    public partial bool IsSaving { get; private set; }

    [ObservableProperty]
    public partial string? Error { get; private set; }

    [ObservableProperty]
    public partial bool Saved { get; private set; }

    public string Title => Existing is null ? "Добавить датчик" : "Настроить датчик";
    public string Unit => Metric.Unit;
    public bool CanChoosePair => Existing is null;
    public bool CanEdit => !IsSaving;
    public bool HasThreshold => Condition.Value.HasValue;
    public bool HasDuplicate => Duplicate is not null;

    partial void OnSelectedCityChanged(City? value) => Duplicate = null;
    partial void OnMetricChanged(SensorMetricOption value) => Duplicate = null;

    [RelayCommand]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        Duplicate = null;
        Error = null;
        if (SelectedCity is null)
        {
            Error = "Выберите город из справочника.";
            return;
        }

        SensorThreshold? threshold = null;
        if (Condition.Value is { } direction)
        {
            if (!double.TryParse(ThresholdText, NumberStyles.Float, SensorConditionOption.Culture, out var value) &&
                !double.TryParse(ThresholdText, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                Error = "Введите число для порога.";
                return;
            }

            threshold = new(direction, value);
            Error = threshold.Value.GetValidationError(Metric.Value);
            if (Error is not null)
            {
                return;
            }
        }

        var key = Existing?.Key ?? new SensorKey(SelectedCity.Id, Metric.Value);
        IsSaving = true;
        try
        {
            if (Existing is not null)
            {
                await _store.UpdateAsync(key, threshold, cancellationToken);
            }
            else if (!await _store.TryAddAsync(key, threshold, cancellationToken))
            {
                Duplicate = (await _store.ListSensorsAsync(cancellationToken)).SingleOrDefault(entry => entry.Key == key);
                Error = Duplicate is null
                    ? "Список датчиков изменился. Повторите сохранение."
                    : "Для этого города и показателя уже есть датчик.";
                return;
            }

            Saved = true;
        }
        catch (SensorException exception)
        {
            Error = exception.Message;
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand(CanExecute = nameof(HasDuplicate))]
    private void EditDuplicate()
    {
        if (Duplicate is { } entry)
        {
            Edit(entry);
        }
    }

    private void Edit(SensorEntry entry)
    {
        Existing = entry;
        SelectedCity = Cities.SingleOrDefault(city => city.Id == entry.Key.CityId);
        Metric = SensorMetricOption.For(entry.Key.Metric);
        Condition = SensorConditionOption.For(entry.Threshold?.Direction);
        ThresholdText = entry.Threshold?.Value.ToString("G", SensorConditionOption.Culture) ?? "";
        Duplicate = null;
        Error = null;
    }
}
