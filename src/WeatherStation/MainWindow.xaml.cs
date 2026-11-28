using System.Windows;
using WeatherStation.Settings.Presentation;
using WeatherStation.Shell;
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
        Navigation.Navigate(typeof(SettingsPage));
    }

    private void OnAboutClick(object sender, RoutedEventArgs e)
    {
        new AboutWindow { Owner = this }.ShowDialog();
    }
}
