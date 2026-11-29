using System.Windows;
using System.Windows.Controls;

namespace WeatherStation.Cities.Presentation;

internal partial class CitiesPage : Page
{
    private readonly CitiesViewModel _viewModel;

    public CitiesPage(CitiesViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e) => await _viewModel.SearchAsync();

    private async void OnShowWeather(object sender, RoutedEventArgs e)
    {
        var selection = _viewModel.ChooseCityAsync();
        ((MainWindow)Window.GetWindow(this)).ShowWeather();
        await selection;
    }
}
