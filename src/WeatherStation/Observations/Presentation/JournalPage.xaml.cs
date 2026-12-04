using System.Windows;
using System.Windows.Controls;
using WeatherStation.Cities.Application;
using WeatherStation.Observations.Application;
using WeatherStation.Settings.Presentation;
using WeatherStation.Shared.Presentation;

namespace WeatherStation.Observations.Presentation;

internal partial class JournalPage : Page
{
    private readonly JournalViewModel _viewModel;
    private readonly ObservationJournal _journal;
    private readonly ICityCatalog _catalog;
    private readonly TimeProvider _clock;
    private readonly IJournalExchange _exchange;
    private readonly SettingsViewModel _settings;
    private readonly IJournalFileDialogs _dialogs;

    public JournalPage(JournalViewModel viewModel, ObservationJournal journal, ICityCatalog catalog, TimeProvider clock,
        IJournalExchange exchange, SettingsViewModel settings, IJournalFileDialogs dialogs)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _journal = journal;
        _catalog = catalog;
        _clock = clock;
        _exchange = exchange;
        _settings = settings;
        _dialogs = dialogs;
        DataContext = viewModel;
    }

    internal Task Loading { get; private set; } = Task.CompletedTask;
    internal Task Exchanging { get; private set; } = Task.CompletedTask;

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loading = _viewModel.LoadAsync();
        await Loading;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => _viewModel.Chart.Hide();

    private void OnExchange(object sender, RoutedEventArgs e) => Exchanging = ExchangeAsync();

    private async Task ExchangeAsync()
    {
        var viewModel = new JournalExchangeViewModel(_exchange);
        var dialog = new JournalExchangeWindow(viewModel, _dialogs, _settings.ExportFolder, _clock)
        {
            Owner = Window.GetWindow(this),
        };
        dialog.ShowDialog();
        if (viewModel.NeedsRefresh)
        {
            await _viewModel.LoadAsync();
        }
    }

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
            ((MainWindow)Window.GetWindow(this)).ShowObservationDetails(selected);
        }
    }
}
