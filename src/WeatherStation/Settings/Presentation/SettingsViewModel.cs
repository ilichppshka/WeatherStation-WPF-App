using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WeatherStation.Settings.Application;
using WeatherStation.Shared.Themes;
using WeatherStation.Weather.Application;

namespace WeatherStation.Settings.Presentation;

internal sealed partial class SettingsViewModel(ISettingsStore store, ThemeService themeService, WeatherSession weather) : ObservableObject
{
    private AppSettings _settings = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSaveError))]
    public partial string? SaveError { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChangeSettings))]
    public partial bool IsSaving { get; private set; }

    public bool HasSaveError => SaveError is not null;
    public bool IsLightTheme => Theme == AppTheme.Light;
    public bool IsDarkTheme => Theme == AppTheme.Dark;
    public bool IsAutoRefreshEnabled => _settings.AutoRefreshWeather;
    public bool CanChangeSettings => !IsSaving;
    public string ExportFolderDisplay => ExportFolder ?? "Папка не выбрана";
    internal string? ExportFolder => _settings.ExportFolder;
    internal AppTheme Theme => _settings.Theme;

    internal async Task InitializeAsync()
    {
        _settings = await store.LoadAsync();
        themeService.Apply(Theme);
        weather.SetAutoRefresh(IsAutoRefreshEnabled);
        NotifySettingsChanged();
    }

    [RelayCommand]
    private Task ChangeThemeAsync(AppTheme theme) => SaveAsync(_settings with { Theme = theme }, "Не удалось сохранить тему.");

    [RelayCommand]
    private Task ChangeAutoRefreshAsync(bool enabled) =>
        SaveAsync(_settings with { AutoRefreshWeather = enabled }, "Не удалось сохранить настройку автообновления.");

    [RelayCommand]
    private Task ChangeExportFolderAsync(string folder) =>
        SaveAsync(_settings with { ExportFolder = folder }, "Не удалось сохранить папку экспорта.");

    private async Task SaveAsync(AppSettings settings, string errorMessage)
    {
        if (IsSaving || settings == _settings)
        {
            NotifySettingsChanged();
            return;
        }

        IsSaving = true;
        SaveError = null;
        try
        {
            await store.SaveAsync(settings);
            var themeChanged = settings.Theme != Theme;
            _settings = settings;
            if (themeChanged)
            {
                themeService.Apply(Theme);
            }

            weather.SetAutoRefresh(IsAutoRefreshEnabled);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            SaveError = $"{errorMessage} {exception.Message}";
        }
        finally
        {
            NotifySettingsChanged();
            IsSaving = false;
        }
    }

    private void NotifySettingsChanged()
    {
        OnPropertyChanged(nameof(IsLightTheme));
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(IsAutoRefreshEnabled));
        OnPropertyChanged(nameof(ExportFolderDisplay));
    }
}
