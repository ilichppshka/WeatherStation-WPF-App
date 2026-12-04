using System.Windows;
using System.Windows.Controls;
using WeatherStation.Settings.Application;
using WeatherStation.Shared.Presentation;

namespace WeatherStation.Settings.Presentation;

internal partial class SettingsPage : Page
{
    private readonly IJournalFileDialogs _dialogs;

    public SettingsPage(SettingsViewModel viewModel, IJournalFileDialogs dialogs)
    {
        InitializeComponent();
        DataContext = viewModel;
        _dialogs = dialogs;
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

    private void OnChooseExportFolder(object sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel { CanChangeSettings: true } viewModel &&
            _dialogs.ChooseExportFolder(Window.GetWindow(this), viewModel.ExportFolder) is { } path)
        {
            viewModel.ChangeExportFolderCommand.Execute(path);
        }
    }
}
