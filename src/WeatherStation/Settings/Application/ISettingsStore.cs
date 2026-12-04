namespace WeatherStation.Settings.Application;

internal interface ISettingsStore
{
    Task<AppSettings> LoadAsync();
    Task SaveAsync(AppSettings settings);
}

internal sealed record AppSettings(AppTheme Theme = AppTheme.Light, bool AutoRefreshWeather = false, string? ExportFolder = null);
