using System.Windows;
using WeatherStation.Cities.Presentation;
using WeatherStation.Observations.Presentation;
using WeatherStation.Sensors.Presentation;
using WeatherStation.Shell;
using WeatherStation.Weather.Presentation;
using Wpf.Ui.Controls;

namespace WeatherStation;

public partial class MainWindow : FluentWindow
{
    private readonly JournalViewModel _journal;

    internal MainWindow(IServiceProvider services, JournalViewModel journal)
    {
        InitializeComponent();
        _journal = journal;
        Navigation.SetServiceProvider(services);
    }

    private void OnNavigationLoaded(object sender, RoutedEventArgs e)
    {
        Navigation.Loaded -= OnNavigationLoaded;
        ShowWeather();
    }

    internal void ShowCities() => Navigation.Navigate(typeof(CitiesPage));

    internal void ShowWeather() => Navigation.Navigate(typeof(WeatherPage));
    internal void ShowJournal() => Navigation.Navigate(typeof(JournalPage));
    internal void ShowAlerts() => Navigation.Navigate(typeof(AlertsPage));

    internal bool DetailsOpenedFromAlerts { get; private set; }

    internal void ShowObservationDetails(JournalRow details, bool fromAlerts = false)
    {
        _journal.Details = details;
        DetailsOpenedFromAlerts = fromAlerts;
        Navigation.Navigate(typeof(ObservationDetailsPage));
    }

    private void OnAboutClick(object sender, RoutedEventArgs e)
    {
        new AboutWindow { Owner = this }.ShowDialog();
    }
}
