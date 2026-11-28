using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WeatherStation.Settings.Application;
using WeatherStation.Shared.Themes;

namespace WeatherStation.Settings.Presentation;

internal sealed partial class SettingsViewModel(IThemeSettingsStore store, ThemeService themeService) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSaveError))]
    public partial string? SaveError { get; private set; }

    public bool HasSaveError => SaveError is not null;
    public bool IsLightTheme => Theme == AppTheme.Light;
    public bool IsDarkTheme => Theme == AppTheme.Dark;
    internal AppTheme Theme { get; private set; }

    internal async Task InitializeAsync() => ApplyTheme(await store.LoadAsync());

    [RelayCommand]
    private async Task ChangeThemeAsync(AppTheme theme)
    {
        if (theme == Theme)
        {
            return;
        }

        SaveError = null;
        try
        {
            await store.SaveAsync(theme);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            SaveError = $"Не удалось сохранить тему. {exception.Message}";
            NotifyThemeSelectionChanged();
            return;
        }

        ApplyTheme(theme);
    }

    private void ApplyTheme(AppTheme theme)
    {
        themeService.Apply(theme);
        Theme = theme;
        NotifyThemeSelectionChanged();
    }

    private void NotifyThemeSelectionChanged()
    {
        OnPropertyChanged(nameof(IsLightTheme));
        OnPropertyChanged(nameof(IsDarkTheme));
    }
}
