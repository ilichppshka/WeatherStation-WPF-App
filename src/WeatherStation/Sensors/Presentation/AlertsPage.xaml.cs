using System.Windows;

namespace WeatherStation.Sensors.Presentation;

internal partial class AlertsPage
{
    private readonly AlertsViewModel _viewModel;

    public AlertsPage(AlertsViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
    }

    internal Task Loading { get; private set; } = Task.CompletedTask;
    internal Task Opening { get; private set; } = Task.CompletedTask;

    private void OnLoaded(object sender, RoutedEventArgs e) => Loading = _viewModel.LoadAsync();

    private void OnOpenObservation(object sender, RoutedEventArgs e)
    {
        if (Opening.IsCompleted && sender is FrameworkElement { DataContext: AlertListItem item })
        {
            Opening = OpenObservationAsync(item.Entry.ObservationId);
        }
    }

    private async Task OpenObservationAsync(Guid id)
    {
        if (await _viewModel.FindObservationAsync(id) is { } details && IsVisible && Window.GetWindow(this) is MainWindow window)
        {
            window.ShowObservationDetails(details, fromAlerts: true);
        }
    }
}
