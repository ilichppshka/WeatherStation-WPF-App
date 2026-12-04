using System.IO;
using WeatherStation.Settings.Application;
using WeatherStation.Settings.Infrastructure;
using Xunit;

namespace WeatherStation.Tests;

public sealed class JsonSettingsStoreTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("weatherstation-tests-");
    private string SettingsPath => Path.Combine(_directory.FullName, "settings.json");

    [Fact]
    public async Task OldThemeAndBothNewSettingsCanBeReadAndReplaced()
    {
        var path = SettingsPath;
        await File.WriteAllTextAsync(path, """{"Theme":"Dark"}""", TestContext.Current.CancellationToken);
        var store = new JsonSettingsStore(path);
        Assert.Equal(new AppSettings(AppTheme.Dark, false), await store.LoadAsync());

        var enabled = new AppSettings(AppTheme.Dark, true);
        await store.SaveAsync(enabled);
        Assert.Equal(enabled, await new JsonSettingsStore(path).LoadAsync());

        var newTheme = enabled with { Theme = AppTheme.Light };
        await store.SaveAsync(newTheme);
        Assert.Equal(newTheme, await new JsonSettingsStore(path).LoadAsync());
        Assert.Single(_directory.EnumerateFiles());
    }

    [Fact]
    public async Task ExportFolderSurvivesRestartAndOtherSettingsChanges()
    {
        var path = SettingsPath;
        await File.WriteAllTextAsync(path, """{"Theme":"Dark","AutoRefreshWeather":true}""", TestContext.Current.CancellationToken);
        var store = new JsonSettingsStore(path);
        var old = await store.LoadAsync();
        Assert.Equal(new AppSettings(AppTheme.Dark, true), old);
        var configured = old with { ExportFolder = _directory.FullName };
        await store.SaveAsync(configured);
        Assert.Equal(configured, await new JsonSettingsStore(path).LoadAsync());
        var light = configured with { Theme = AppTheme.Light };
        await store.SaveAsync(light);
        Assert.Equal(light, await new JsonSettingsStore(path).LoadAsync());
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

        Assert.Equal(new AppSettings(), await new JsonSettingsStore(path).LoadAsync());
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
