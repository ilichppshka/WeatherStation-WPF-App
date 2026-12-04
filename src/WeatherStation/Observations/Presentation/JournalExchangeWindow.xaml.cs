using System.ComponentModel;
using System.Windows;
using WeatherStation.Shared.Presentation;
using Wpf.Ui.Controls;

namespace WeatherStation.Observations.Presentation;

internal partial class JournalExchangeWindow : FluentWindow
{
    private readonly JournalExchangeViewModel _viewModel;
    private readonly IJournalFileDialogs _dialogs;
    private readonly string? _exportFolder;
    private readonly TimeProvider _clock;

    public JournalExchangeWindow(JournalExchangeViewModel viewModel, IJournalFileDialogs dialogs, string? exportFolder, TimeProvider clock)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _dialogs = dialogs;
        _exportFolder = exportFolder;
        _clock = clock;
        DataContext = viewModel;
        MaxHeight = SystemParameters.WorkArea.Height;
    }

    private void OnImport(object sender, RoutedEventArgs e)
    {
        if (_viewModel.CanStart && _dialogs.ChooseImportFile(this) is { } file)
        {
            _viewModel.ImportCommand.Execute(file);
        }
    }

    private void OnExport(object sender, RoutedEventArgs e)
    {
        var suggestedName = FormattableString.Invariant($"weatherstation-{_clock.GetLocalNow():yyyy-MM-dd_HHmmss}.json");
        if (_viewModel.CanStart && _dialogs.ChooseExportFile(this, _exportFolder, suggestedName) is { } file)
        {
            _viewModel.ExportCommand.Execute(file);
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e) => e.Cancel = _viewModel.IsBusy;
}
