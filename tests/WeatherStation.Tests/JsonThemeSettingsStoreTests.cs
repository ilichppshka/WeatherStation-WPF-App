using System.IO;
using WeatherStation.Settings.Application;
using WeatherStation.Settings.Infrastructure;
using Xunit;

namespace WeatherStation.Tests;

public sealed class JsonThemeSettingsStoreTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("weatherstation-tests-");
    private string SettingsPath => Path.Combine(_directory.FullName, "settings.json");

    [Fact]
    public async Task SavedThemeCanBeReadAndReplaced()
    {
        var path = SettingsPath;
        var store = new JsonThemeSettingsStore(path);

        await store.SaveAsync(AppTheme.Dark);
        Assert.Equal(AppTheme.Dark, await new JsonThemeSettingsStore(path).LoadAsync());

        await store.SaveAsync(AppTheme.Light);
        Assert.Equal(AppTheme.Light, await new JsonThemeSettingsStore(path).LoadAsync());
        Assert.Single(_directory.EnumerateFiles());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{")]
    [InlineData("""{"Theme":"Sepia"}""")]
    public async Task UnavailableOrInvalidThemeDefaultsToLight(string? json)
    {
        var path = SettingsPath;
        if (json is not null)
        {
            await File.WriteAllTextAsync(path, json, TestContext.Current.CancellationToken);
        }

        Assert.Equal(AppTheme.Light, await new JsonThemeSettingsStore(path).LoadAsync());
    }

    public void Dispose()
    {
        foreach (var file in _directory.EnumerateFiles())
        {
            file.Delete();
        }

        _directory.Delete();
    }
}
