using System.Windows;
using WeatherStation.Settings.Application;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace WeatherStation.Shared.Themes;

internal sealed class ThemeService
{
    public void Apply(AppTheme theme)
    {
        var app = System.Windows.Application.Current;
        app.Dispatcher.VerifyAccess();

        var dictionaries = app.Resources.MergedDictionaries;
        var currentPalette = dictionaries.Single(dictionary => dictionary.Contains("WeatherStationWindowBrush"));
        dictionaries[dictionaries.IndexOf(currentPalette)] = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/WeatherStation;component/Shared/Themes/{theme}.xaml"),
        };

        var libraryTheme = theme == AppTheme.Dark ? ApplicationTheme.Dark : ApplicationTheme.Light;
        ApplicationThemeManager.Apply(libraryTheme, WindowBackdropType.None);
    }
}
