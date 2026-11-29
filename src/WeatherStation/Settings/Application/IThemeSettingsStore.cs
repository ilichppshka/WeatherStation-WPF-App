namespace WeatherStation.Settings.Application;

internal interface IThemeSettingsStore
{
    Task<AppTheme> LoadAsync();
    Task SaveAsync(AppTheme theme);
}
