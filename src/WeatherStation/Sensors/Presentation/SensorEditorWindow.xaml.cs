using System.ComponentModel;
using System.Windows;
using Wpf.Ui.Controls;

namespace WeatherStation.Sensors.Presentation;

internal partial class SensorEditorWindow : FluentWindow
{
    private readonly SensorEditorViewModel _viewModel;

    public SensorEditorWindow(SensorEditorViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        MaxHeight = SystemParameters.WorkArea.Height;
        _viewModel.PropertyChanged += OnViewModelChanged;
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SensorEditorViewModel.Saved) && _viewModel.Saved)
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
