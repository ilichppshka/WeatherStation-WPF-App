using System.ComponentModel;
using System.Windows;
using Wpf.Ui.Controls;

namespace WeatherStation.Observations.Presentation;

internal partial class ObservationEditorWindow : FluentWindow
{
    private readonly ObservationEditorViewModel _viewModel;

    public ObservationEditorWindow(ObservationEditorViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        MaxHeight = SystemParameters.WorkArea.Height;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        _viewModel.PropertyChanged += OnViewModelChanged;
        await _viewModel.InitializeAsync();
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ObservationEditorViewModel.Saved) && _viewModel.Saved)
        {
            DialogResult = true;
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        e.Cancel = _viewModel.IsSaving && !_viewModel.Saved;
        if (!e.Cancel)
        {
            _viewModel.PropertyChanged -= OnViewModelChanged;
        }
    }
}
