using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WeatherStation.Cities.Application;
using WeatherStation.Observations.Application;
using WeatherStation.Observations.Domain;

namespace WeatherStation.Observations.Presentation;

internal sealed partial class JournalViewModel(IObservationStore store, ICityCatalog catalog, TimeProvider clock) : ObservableObject
{
    private static readonly FilterOption<int?> AllCities = new(null, "Все города");
    private static readonly FilterOption<string?> AllTags = new(null, "Все теги");
    private static readonly FilterOption<ObservationSource?> AllSources = new(null, "Все источники");
    private CancellationTokenSource? _refresh;

    public IReadOnlyList<FilterOption<ObservationSource?>> SourceOptions { get; } =
        [AllSources, new(ObservationSource.Manual, "Ручной замер"), new(ObservationSource.OpenMeteo, "Open-Meteo")];

    [ObservableProperty]
    public partial IReadOnlyList<FilterOption<int?>> CityOptions { get; private set; } = [AllCities];

    [ObservableProperty]
    public partial IReadOnlyList<FilterOption<string?>> TagOptions { get; private set; } = [AllTags];

    [ObservableProperty]
    public partial FilterOption<int?>? CityFilter { get; set; } = AllCities;

    [ObservableProperty]
    public partial FilterOption<ObservationSource?>? SourceFilter { get; set; } = AllSources;

    [ObservableProperty]
    public partial FilterOption<string?>? TagFilter { get; set; } = AllTags;

    [ObservableProperty]
    public partial DateTime? FromDate { get; set; }

    [ObservableProperty]
    public partial DateTime? ThroughDate { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial bool FiltersExpanded { get; set; }

    [ObservableProperty]
    public partial bool OldestFirst { get; set; }

    [ObservableProperty]
    public partial bool GroupByCity { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status), nameof(Count), nameof(DisplayAverageTemperature))]
    public partial IReadOnlyList<JournalRow> Entries { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    public partial JournalRow? Selected { get; set; }

    [ObservableProperty]
    public partial JournalRow? Details { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status))]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status))]
    public partial string? Error { get; private set; }

    public bool HasSelection => Selected is not null;
    public string? Status => Error ?? (IsLoading ? "Загрузка журнала…" : Count == 0 ? "Наблюдения не найдены." : null);
    public int Count => Entries.Count;
    internal double? AverageTemperature => Entries.Select(row => row.Observation.Data.Measurements.Temperature).Average();
    public string DisplayAverageTemperature => AverageTemperature is { } average
        ? $"{average.ToString("0.##", JournalRow.Culture)} °C"
        : "Нет данных";
    public ICollectionView EntriesView { get; private set; } = new ListCollectionView(Array.Empty<JournalRow>());

    partial void OnEntriesChanged(IReadOnlyList<JournalRow> value)
    {
        EntriesView = new ListCollectionView(value.ToList());
        ConfigureView();
        OnPropertyChanged(nameof(EntriesView));
    }

    partial void OnOldestFirstChanged(bool value) => ConfigureView();

    partial void OnGroupByCityChanged(bool value) => ConfigureView();

    private void ConfigureView()
    {
        using (EntriesView.DeferRefresh())
        {
            EntriesView.SortDescriptions.Clear();
            EntriesView.SortDescriptions.Add(new SortDescription(nameof(JournalRow.ObservedAtUtcTicks),
                OldestFirst ? ListSortDirection.Ascending : ListSortDirection.Descending));
            var groups = EntriesView.GroupDescriptions!;
            groups.Clear();
            if (GroupByCity)
            {
                groups.Add(new PropertyGroupDescription(nameof(JournalRow.CityGroup)));
            }
        }
    }

    public async Task LoadAsync()
    {
        try
        {
            var cities = await catalog.SearchAsync("");
            var tags = await store.ListTagsAsync();
            var cityId = CityFilter?.Value;
            var tagName = TagFilter?.Value;
            CityOptions = [AllCities, .. cities.Select(city => new FilterOption<int?>(city.Id, city.DisplayName))];
            TagOptions = [AllTags, .. tags.Select(tag => new FilterOption<string?>(tag, tag))];
            CityFilter = CityOptions.FirstOrDefault(option => option.Value == cityId) ?? AllCities;
            TagFilter = TagOptions.FirstOrDefault(option => option.Value == tagName) ?? AllTags;
            await RefreshAsync();
        }
        catch (Exception exception) when (exception is CityCatalogException or ObservationException)
        {
            Error = exception.Message;
        }
    }

    public async Task DeleteAsync(Guid id)
    {
        try
        {
            await store.DeleteAsync(id);
            await RefreshAsync();
        }
        catch (ObservationException exception)
        {
            Error = exception.Message;
        }
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        using var request = new CancellationTokenSource();
        _refresh?.Cancel();
        _refresh = request;
        Error = null;
        IsLoading = true;
        try
        {
            var filter = ObservationFilter.ForLocalDates(SearchText, CityFilter?.Value, SourceFilter?.Value,
                TagFilter?.Value, FromDate, ThroughDate, clock.LocalTimeZone);
            var entries = await store.ListAsync(filter, request.Token);
            if (_refresh == request)
            {
                var previous = Selected?.Observation.Id;
                Entries = [.. entries.Select(entry => new JournalRow(entry))];
                Selected = Entries.FirstOrDefault(entry => entry.Observation.Id == previous);
            }
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
        }
        catch (ObservationException exception)
        {
            if (_refresh == request)
            {
                Error = exception.Message;
            }
        }
        finally
        {
            if (_refresh == request)
            {
                _refresh = null;
                IsLoading = false;
            }
        }
    }

    [RelayCommand]
    private Task ResetFiltersAsync()
    {
        SearchText = "";
        CityFilter = AllCities;
        SourceFilter = AllSources;
        TagFilter = AllTags;
        FromDate = null;
        ThroughDate = null;
        return RefreshAsync();
    }
}

internal sealed record FilterOption<T>(T Value, string Label);
