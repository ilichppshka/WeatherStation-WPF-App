using System.IO;
using System.Text.Json;
using WeatherStation.Settings.Application;

namespace WeatherStation.Settings.Infrastructure;

internal sealed class JsonSettingsStore(string path) : ISettingsStore
{
    public async Task<AppSettings> LoadAsync()
    {
        try
        {
            var json = await File.ReadAllTextAsync(path).ConfigureAwait(false);
            var settings = JsonSerializer.Deserialize<SettingsFile>(json);
            var theme = settings?.Theme == nameof(AppTheme.Dark) ? AppTheme.Dark : AppTheme.Light;
            return new AppSettings(theme, settings?.AutoRefreshWeather == true, settings?.ExportFolder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new AppSettings();
        }
    }

    public Task SaveAsync(AppSettings settings) => Task.Run(async () =>
    {
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        var temporaryPath = Path.Combine(directory, Path.GetRandomFileName());

        try
        {
            var json = JsonSerializer.Serialize(new SettingsFile(settings.Theme.ToString(), settings.AutoRefreshWeather, settings.ExportFolder));
            await File.WriteAllTextAsync(temporaryPath, json).ConfigureAwait(false);
            File.Move(temporaryPath, path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TryDeleteTemporaryFile(temporaryPath);
            throw;
        }
    });

    private static void TryDeleteTemporaryFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Preserve the original save error if cleanup also fails.
        }
    }

    private sealed record SettingsFile(string? Theme, bool AutoRefreshWeather = false, string? ExportFolder = null);
}
