using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WeatherStation.Cities.Application;
using WeatherStation.Cities.Domain;
using WeatherStation.Core;
using WeatherStation.Observations.Application;
using WeatherStation.Observations.Domain;

namespace WeatherStation.Observations.Presentation;

internal sealed partial class ObservationEditorViewModel : ObservableObject
{
    private readonly ObservationJournal _journal;
    private readonly ICityCatalog _catalog;
    private readonly TimeProvider _clock;
    private readonly DateTime _initialLocalTime;

    public ObservationEditorViewModel(ObservationJournal journal, ICityCatalog catalog, TimeProvider clock, JournalRow? entry)
    {
        _journal = journal;
        _catalog = catalog;
        _clock = clock;
        Entry = entry;
        var data = entry?.Observation.Data;
        var dateTime = data is null ? clock.GetLocalNow() : TimeZoneInfo.ConvertTime(data.ObservedAt, clock.LocalTimeZone);
        _initialLocalTime = new(dateTime.Year, dateTime.Month, dateTime.Day, dateTime.Hour, dateTime.Minute, dateTime.Second);
        DateText = dateTime.ToString("dd.MM.yyyy", JournalRow.Culture);
        TimeText = dateTime.ToString("HH:mm:ss", JournalRow.Culture);
        if (data is not null)
        {
            Temperature = FormatForInput(data.Measurements.Temperature);
            Humidity = FormatForInput(data.Measurements.Humidity);
            WindSpeed = FormatForInput(data.Measurements.WindSpeed);
            Note = data.Note;
            Tags = new ObservableCollection<string>(data.Tags);
        }
    }

    public JournalRow? Entry { get; }
    public string Title => Entry is null ? "Добавить наблюдение" : "Редактировать наблюдение";
    public bool CanChangeMeasurement => Entry?.Observation.Source != ObservationSource.OpenMeteo;
    public bool HasOriginalMeasurement => !CanChangeMeasurement;
    public ObservableCollection<string> Tags { get; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<string> AvailableTags { get; private set; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddTagCommand))]
    public partial string TagText { get; set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<City> Cities { get; private set; } = [];

    [ObservableProperty]
    public partial City? SelectedCity { get; set; }

    [ObservableProperty]
    public partial string DateText { get; set; }

    [ObservableProperty]
    public partial string TimeText { get; set; }

    [ObservableProperty]
    public partial string Temperature { get; set; } = "";

    [ObservableProperty]
    public partial string Humidity { get; set; } = "";

    [ObservableProperty]
    public partial string WindSpeed { get; set; } = "";

    [ObservableProperty]
    public partial string Note { get; set; } = "";

    [ObservableProperty]
    public partial string? Error { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit), nameof(CanClose))]
    public partial bool IsSaving { get; private set; }

    [ObservableProperty]
    public partial bool Saved { get; private set; }

    public bool CanEdit => !IsLoading && !IsSaving;
    public bool CanClose => !IsSaving;

    public async Task InitializeAsync()
    {
        IsLoading = true;
        try
        {
            if (CanChangeMeasurement)
            {
                Cities = await _catalog.SearchAsync("");
                SelectedCity = Cities.FirstOrDefault(city => city.Id == Entry?.Observation.Data.CityId);
            }

            AvailableTags = await _journal.ListTagsAsync();
        }
        catch (Exception exception) when (exception is CityCatalogException or ObservationException)
        {
            Error = exception.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanAddTag))]
    private void AddTag()
    {
        var name = TagText.Trim();
        if (name.Length > 0)
        {
            var key = SearchKey.Normalize(name);
            if (!Tags.Any(tag => SearchKey.Normalize(tag) == key))
            {
                Tags.Add(AvailableTags.FirstOrDefault(tag => SearchKey.Normalize(tag) == key) ?? name);
            }

            TagText = "";
        }
    }

    [RelayCommand]
    private void RemoveTag(string tag) => Tags.Remove(tag);

    private bool CanAddTag() => !string.IsNullOrWhiteSpace(TagText);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        Error = null;
        IsSaving = true;
        try
        {
            var original = Entry?.Observation;
            var tags = Tags.ToArray();
            var draft = HasOriginalMeasurement
                ? original!.Data with { Note = Note, Tags = tags }
                : new ObservationDraft(SelectedCity?.Id ?? 0, ParseTime(),
                    new(ParseMeasurement(Temperature, "температуру"), ParseMeasurement(Humidity, "влажность"),
                        ParseMeasurement(WindSpeed, "скорость ветра")), Note, tags);
            if (original is null)
            {
                await _journal.AddManualAsync(draft);
            }
            else
            {
                await _journal.EditAsync(original.Id, draft);
            }

            Saved = true;
        }
        catch (ObservationException exception)
        {
            Error = exception.Message;
        }
        finally
        {
            IsSaving = false;
        }
    }

    private bool CanSave() => !IsLoading;

    private DateTimeOffset ParseTime()
    {
        if (!DateOnly.TryParseExact(DateText.Trim(), "d.M.yyyy", JournalRow.Culture, DateTimeStyles.None, out var date)
            || !TimeOnly.TryParseExact(TimeText.Trim(), ["H:mm", "H:mm:ss"], JournalRow.Culture, DateTimeStyles.None, out var time))
        {
            throw new ObservationException("Укажите дату в формате ДД.ММ.ГГГГ и время в формате ЧЧ:ММ или ЧЧ:ММ:СС.");
        }

        var local = date.ToDateTime(time);
        if (local == _initialLocalTime && Entry?.Observation.Data.ObservedAt is { } original)
        {
            return original;
        }

        var zone = _clock.LocalTimeZone;
        if (zone.IsInvalidTime(local))
        {
            throw new ObservationException("Это время отсутствует в часовом поясе компьютера. Укажите другое время.");
        }

        var utc = TimeZoneInfo.ConvertTimeToUtc(local, zone);
        return new DateTimeOffset(local, local - utc);
    }

    private static double? ParseMeasurement(string text, string field)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (double.TryParse(text, NumberStyles.Float, JournalRow.Culture, out var value)
            || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            return value;
        }

        throw new ObservationException($"Введите число в поле показателя «{field}».");
    }

    private static string FormatForInput(double? value) => value?.ToString("G", JournalRow.Culture) ?? "";
}
