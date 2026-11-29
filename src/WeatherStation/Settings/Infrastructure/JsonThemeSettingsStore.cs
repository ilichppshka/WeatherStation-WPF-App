using System.IO;
using System.Text.Json;
using WeatherStation.Settings.Application;

namespace WeatherStation.Settings.Infrastructure;

internal sealed class JsonThemeSettingsStore(string path) : IThemeSettingsStore
{
    public async Task<AppTheme> LoadAsync()
    {
        try
        {
            var json = await File.ReadAllTextAsync(path).ConfigureAwait(false);
            var settings = JsonSerializer.Deserialize<ThemeSettings>(json);
            return settings?.Theme == nameof(AppTheme.Dark) ? AppTheme.Dark : AppTheme.Light;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return AppTheme.Light;
        }
    }

    public Task SaveAsync(AppTheme theme) => Task.Run(async () =>
    {
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        var temporaryPath = Path.Combine(directory, Path.GetRandomFileName());

        try
        {
            var json = JsonSerializer.Serialize(new ThemeSettings(theme.ToString()));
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

    private sealed record ThemeSettings(string Theme);
}
