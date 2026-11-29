using System.Windows;
using WeatherStation.Cities.Presentation;
using WeatherStation.Shell;
using WeatherStation.Weather.Presentation;
using Wpf.Ui.Controls;

namespace WeatherStation;

public partial class MainWindow : FluentWindow
{
    public MainWindow(IServiceProvider services)
    {
        InitializeComponent();
        Navigation.SetServiceProvider(services);
    }

    private void OnNavigationLoaded(object sender, RoutedEventArgs e)
    {
        Navigation.Loaded -= OnNavigationLoaded;
        ShowWeather();
    }

    internal void ShowCities() => Navigation.Navigate(typeof(CitiesPage));

    internal void ShowWeather() => Navigation.Navigate(typeof(WeatherPage));

    private void OnAboutClick(object sender, RoutedEventArgs e)
    {
        new AboutWindow { Owner = this }.ShowDialog();
    }
}
