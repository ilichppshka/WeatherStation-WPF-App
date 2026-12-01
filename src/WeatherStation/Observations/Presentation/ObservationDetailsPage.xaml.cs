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

    private void OnBack(object sender, RoutedEventArgs e) => ((MainWindow)Window.GetWindow(this)).ShowJournal();
}
