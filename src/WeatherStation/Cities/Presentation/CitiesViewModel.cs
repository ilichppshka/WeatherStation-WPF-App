using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WeatherStation.Cities.Application;
using WeatherStation.Cities.Domain;
using WeatherStation.Weather.Application;

namespace WeatherStation.Cities.Presentation;

internal sealed partial class CitiesViewModel(ICityCatalog catalog, WeatherSession weather, CityImporter importer) : ObservableObject
{
    private CancellationTokenSource? _search;

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedCity))]
    public partial City? SelectedCity { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SearchStatus))]
    public partial IReadOnlyList<City> Cities { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SearchStatus))]
    public partial bool IsSearching { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SearchStatus))]
    public partial string? SearchError { get; private set; }

    [ObservableProperty]
    public partial string? ImportProgress { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImportReport))]
    public partial string? ImportReport { get; private set; }

    public bool HasSelectedCity => SelectedCity is not null;
    public bool HasImportReport => ImportReport is not null;

    public string? SearchStatus => SearchError
        ?? (IsSearching ? "Поиск городов…" : Cities.Count == 0 ? "Города не найдены." : null);

    partial void OnSearchTextChanged(string value) => _ = SearchAsync();

    public Task ChooseCityAsync() => SelectedCity is { } city ? weather.SelectAsync(city) : Task.CompletedTask;

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task ImportAsync(CancellationToken cancellationToken)
    {
        ImportReport = null;
        ImportProgress = "Подготовка импорта…";
        var progress = new Progress<CityImportProgress>(current =>
            ImportProgress = $"Загрузка — {current.Region} ({current.Current} из {current.Total})");
        var report = await importer.ImportAsync(progress, cancellationToken);
        var status = report.Cancelled ? "Импорт отменён." : "Импорт завершён.";
        ImportReport = string.Join(Environment.NewLine, new[] { $"{status} Добавлено: {report.Added}. Пропущено: {report.Skipped}." }
            .Concat(report.Details));
        await SearchAsync();
    }

    public async Task SearchAsync()
    {
        using var search = new CancellationTokenSource();
        _search?.Cancel();
        _search = search;
        SearchError = null;
        IsSearching = true;

        try
        {
            var cities = await catalog.SearchAsync(SearchText, search.Token);
            if (_search == search)
            {
                Cities = cities;
            }
        }
        catch (OperationCanceledException) when (search.IsCancellationRequested)
        {
        }
        catch (CityCatalogException exception)
        {
            if (_search == search)
            {
                SearchError = exception.Message;
            }
        }
        finally
        {
            if (_search == search)
            {
                _search = null;
                IsSearching = false;
            }
        }
    }
}
