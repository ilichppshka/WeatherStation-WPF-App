using System.Windows;
using System.Windows.Controls;
using WeatherStation.Cities.Application;
using WeatherStation.Observations.Application;

namespace WeatherStation.Observations.Presentation;

internal partial class JournalPage : Page
{
    private readonly JournalViewModel _viewModel;
    private readonly ObservationJournal _journal;
    private readonly ICityCatalog _catalog;
    private readonly TimeProvider _clock;

    public JournalPage(JournalViewModel viewModel, ObservationJournal journal, ICityCatalog catalog, TimeProvider clock)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _journal = journal;
        _catalog = catalog;
        _clock = clock;
        DataContext = viewModel;
    }

    internal Task Loading { get; private set; } = Task.CompletedTask;

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loading = _viewModel.LoadAsync();
        await Loading;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => _viewModel.Chart.Hide();

    private async void OnAdd(object sender, RoutedEventArgs e) => await EditAsync(null);

    private async void OnEdit(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Selected is { } selected)
        {
            await EditAsync(selected);
        }
    }

    private async Task EditAsync(JournalRow? entry)
    {
        var editor = new ObservationEditorWindow(new ObservationEditorViewModel(_journal, _catalog, _clock, entry))
        {
            Owner = Window.GetWindow(this)
        };
        if (editor.ShowDialog() == true)
        {
            await _viewModel.LoadAsync();
        }
    }

    private async void OnDelete(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Selected is not { } selected)
        {
            return;
        }

        var dialog = new Wpf.Ui.Controls.MessageBox
        {
            Owner = Window.GetWindow(this),
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Title = "Удалить наблюдение?",
            Content = $"{selected.City} · {selected.LocalTime}",
            PrimaryButtonText = "Удалить",
            CloseButtonText = "Отмена"
        };
        if (await dialog.ShowDialogAsync() == Wpf.Ui.Controls.MessageBoxResult.Primary)
        {
            await _viewModel.DeleteAsync(selected.Observation.Id);
        }
    }

    private void OnOpenDetails(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Selected is { } selected)
        {
            _viewModel.Details = selected;
            ((MainWindow)Window.GetWindow(this)).ShowObservationDetails();
        }
    }
}
