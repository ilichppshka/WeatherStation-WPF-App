using System.Windows;
using System.Windows.Controls;
using WeatherStation.Settings.Application;

namespace WeatherStation.Settings.Presentation;

internal partial class SettingsPage : Page
{
    public SettingsPage(SettingsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnThemeChecked(object sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel viewModel
            && ((RadioButton)sender).Tag is AppTheme theme
            && theme != viewModel.Theme
            && viewModel.CanChangeSettings
            && viewModel.ChangeThemeCommand.CanExecute(theme))
        {
            viewModel.ChangeThemeCommand.Execute(theme);
        }
    }

    private void OnAutoRefreshClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel { CanChangeSettings: true } viewModel)
        {
            viewModel.ChangeAutoRefreshCommand.Execute(((CheckBox)sender).IsChecked == true);
        }
    }
}
