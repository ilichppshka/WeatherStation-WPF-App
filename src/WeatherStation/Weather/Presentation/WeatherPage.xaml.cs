using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;

namespace WeatherStation.Weather.Presentation;

internal partial class WeatherPage : Page
{
    public WeatherPage(WeatherViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnChooseCity(object sender, RoutedEventArgs e) => ((MainWindow)Window.GetWindow(this)).ShowCities();

    private void OnOpenSource(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }
}
