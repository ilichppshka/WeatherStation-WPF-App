using System.Windows;
using System.Windows.Controls;

namespace WeatherStation.Observations.Presentation;

internal partial class ObservationDetailsPage : Page
{
    public ObservationDetailsPage(JournalViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is MainWindow window)
        {
            BackButton.Content = window.DetailsOpenedFromAlerts ? "К предупреждениям" : "К журналу";
        }
    }

    private void OnBack(object sender, RoutedEventArgs e)
    {
        var window = (MainWindow)Window.GetWindow(this);
        if (window.DetailsOpenedFromAlerts)
        {
            window.ShowAlerts();
        }
        else
        {
            window.ShowJournal();
        }
    }
}
