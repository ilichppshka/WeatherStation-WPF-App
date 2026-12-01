using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using WeatherStation.Cities.Domain;
using WeatherStation.Cities.Presentation;
using WeatherStation.Observations.Application;
using WeatherStation.Observations.Presentation;
using WeatherStation.Settings.Application;
using WeatherStation.Settings.Presentation;
using WeatherStation.Shell;
using WeatherStation.Weather.Application;
using WeatherStation.Weather.Presentation;
using Xunit;
using NavigationView = Wpf.Ui.Controls.NavigationView;
using NavigationViewItem = Wpf.Ui.Controls.NavigationViewItem;

namespace WeatherStation.Tests;

public class MainWindowTests
{
    [WpfFact]
    public async Task WindowRestoresSavedThemeAndKeepsItWhenSavingFails()
    {
        var directory = Directory.CreateTempSubdirectory("weatherstation-window-");
        var path = Path.Combine(directory.FullName, "settings.json");
        var app = new App();
        app.InitializeComponent();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

        try
        {
            using var firstHost = Program.CreateHost([], path, services => services.AddSingleton<IWeatherClient, TestWeatherClient>());
            var firstWindow = await Program.ShowMainWindowAsync(app, firstHost.Services);
            await CheckCitySelectionAsync(firstWindow);
            await CheckJournalNavigationAsync(firstWindow, firstHost.Services.GetRequiredService<ObservationJournal>(),
                firstHost.Services.GetRequiredService<IObservationStore>());
            var settings = await GetSettingsAsync(firstWindow);
            var light = AssertTheme(firstWindow, settings, AppTheme.Light);
            firstWindow.ShowWeather();
            var restoredPage = await GetPageAsync<WeatherPage>(firstWindow);
            Assert.StartsWith("Казань", Assert.IsType<WeatherViewModel>(restoredPage.DataContext).CityName);
            settings = await GetSettingsAsync(firstWindow);

            await ChooseThemeAsync(settings, AppTheme.Dark);
            var dark = AssertTheme(firstWindow, settings, AppTheme.Dark);
            Assert.NotEqual(light, dark);
            await ChooseAutoRefreshAsync(settings, true);
            Assert.True(GetAutoRefreshOption(settings).IsChecked);
            await CheckAboutWindowAsync(firstWindow, settings, dark);
            firstWindow.Close();

            using var secondHost = Program.CreateHost([], path);
            var secondWindow = await Program.ShowMainWindowAsync(app, secondHost.Services);
            settings = await GetSettingsAsync(secondWindow);
            Assert.Equal(dark, AssertTheme(secondWindow, settings, AppTheme.Dark));
            Assert.True(GetAutoRefreshOption(settings).IsChecked);

            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                await ChooseAutoRefreshAsync(settings, false);
                Assert.True(GetAutoRefreshOption(settings).IsChecked);
                Assert.Contains(Descendants(settings).OfType<TextBlock>(),
                    text => text.IsVisible && text.Text.StartsWith("Не удалось сохранить настройку автообновления.", StringComparison.Ordinal));

                await ChooseThemeAsync(settings, AppTheme.Light);
                AssertTheme(secondWindow, settings, AppTheme.Dark);
                Assert.Contains(Descendants(settings).OfType<TextBlock>(),
                    text => text.IsVisible && text.Text.StartsWith("Не удалось сохранить тему.", StringComparison.Ordinal));
            }

            await ChooseThemeAsync(settings, AppTheme.Light);
            Assert.Equal(light, AssertTheme(secondWindow, settings, AppTheme.Light));
            await CheckAboutWindowAsync(secondWindow, settings, light);
            secondWindow.Close();

            using var thirdHost = Program.CreateHost([], path);
            var thirdWindow = await Program.ShowMainWindowAsync(app, thirdHost.Services);
            settings = await GetSettingsAsync(thirdWindow);
            Assert.Equal(light, AssertTheme(thirdWindow, settings, AppTheme.Light));
        }
        finally
        {
            app.Shutdown();
            File.Delete(path);
            File.Delete(Path.Combine(directory.FullName, "weatherstation.db"));
            directory.Delete();
        }
    }

    private static async Task CheckCitySelectionAsync(MainWindow window)
    {
        var weatherPage = await GetPageAsync<WeatherPage>(window);
        var chooseCity = Assert.Single(Descendants(weatherPage).OfType<Button>(), button =>
            button.IsVisible && Equals(button.Content, "Выбрать город"));
        chooseCity.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        var citiesPage = await GetPageAsync<CitiesPage>(window);
        var citiesViewModel = Assert.IsType<CitiesViewModel>(citiesPage.DataContext);
        await citiesViewModel.SearchAsync();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var import = Assert.Single(Descendants(citiesPage).OfType<Button>(), button => Equals(button.Content, "Импорт из Википедии"));
        Assert.InRange(import.TranslatePoint(new Point(0, import.ActualHeight), window).Y, 0, window.ActualHeight);

        citiesViewModel.SearchText = "КАЗАН";
        await citiesViewModel.SearchAsync();
        var city = Assert.Single(citiesViewModel.Cities);
        Assert.Equal("Республика Татарстан", city.Region);
        Assert.Single(Descendants(citiesPage).OfType<ListBox>()).SelectedItem = city;
        var showWeather = Assert.Single(Descendants(citiesPage).OfType<Button>(), button => Equals(button.Content, "Показать погоду"));
        showWeather.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        weatherPage = await GetPageAsync<WeatherPage>(window);
        var weather = Assert.IsType<WeatherViewModel>(weatherPage.DataContext);
        Assert.Equal(city.DisplayName, weather.CityName);
        Assert.Equal("10 °C", weather.Temperature);
        Assert.Equal(7, weather.Days.Count);
    }

    private static async Task<SettingsPage> GetSettingsAsync(MainWindow window)
    {
        if (!Descendants(window).OfType<SettingsPage>().Any())
        {
            Assert.Single(Descendants(window).OfType<NavigationView>()).Navigate(typeof(SettingsPage));
        }

        return await GetPageAsync<SettingsPage>(window);
    }

    private static async Task CheckJournalNavigationAsync(MainWindow window, ObservationJournal journal, IObservationStore store)
    {
        var token = TestContext.Current.CancellationToken;
        var observedAt = DateTimeOffset.UnixEpoch.ToOffset(TimeSpan.FromHours(10));
        await journal.AddManualAsync(new(5, observedAt, new(null, 60, null), "Вечер", []), token);
        await journal.SaveWeatherAsync(3, observedAt.AddMinutes(10), new(10, null, 2), token);

        var navigation = Assert.Single(Descendants(window).OfType<NavigationView>());
        var journalItem = Assert.Single(navigation.MenuItems.OfType<NavigationViewItem>(),
            item => Equals(item.Content, "Журнал наблюдений"));
        Assert.Same(typeof(JournalPage), journalItem.TargetPageType);
        Assert.True(navigation.Navigate(typeof(JournalPage)));
        var page = await GetPageAsync<JournalPage>(window);
        var viewModel = Assert.IsType<JournalViewModel>(page.DataContext);
        await page.Loading;
        Assert.Equal(2, viewModel.Entries.Count);
        viewModel.Selected = Assert.Single(viewModel.Entries, row => row.Source == "Ручной замер");
        var id = viewModel.Selected.Observation.Id;
        var dismiss = window.Dispatcher.InvokeAsync(() =>
        {
            var dialog = Assert.Single(Application.Current.Windows.OfType<Wpf.Ui.Controls.MessageBox>());
            try
            {
                Assert.Equal("Отмена", dialog.CloseButtonText);
                Assert.Same(window, dialog.Owner);
            }
            finally
            {
                dialog.TemplateButtonCommand.Execute(Wpf.Ui.Controls.MessageBoxButton.Close);
            }
        }, DispatcherPriority.ApplicationIdle);
        Assert.Single(Descendants(page).OfType<Button>(), button => Equals(button.Content, "Удалить"))
            .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        await dismiss;
        Assert.NotNull(await store.FindAsync(id, token));

        foreach (var source in new[] { "Ручной замер", "Open-Meteo" })
        {
            page = await GetPageAsync<JournalPage>(window);
            await page.Loading;
            viewModel.Selected = Assert.Single(viewModel.Entries, row => row.Source == source);
            Assert.Single(Descendants(page).OfType<Button>(), button => Equals(button.Content, "Подробнее"))
                .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var details = await GetPageAsync<ObservationDetailsPage>(window);
            var text = Descendants(details).OfType<TextBlock>().Select(block => block.Text).ToArray();
            Assert.Contains($"Источник — {source}", text);
            Assert.Contains(text, line => line.EndsWith("UTC+10:00", StringComparison.Ordinal));
            Assert.Contains(text, line => line.Contains("Нет данных", StringComparison.Ordinal));
            Assert.Single(Descendants(details).OfType<Button>(), button => Equals(button.Content, "К журналу"))
                .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }

        window.ShowWeather();
        var weather = await GetPageAsync<WeatherPage>(window);
        Assert.StartsWith("Казань", Assert.IsType<WeatherViewModel>(weather.DataContext).CityName);
    }

    private static async Task<T> GetPageAsync<T>(MainWindow window) where T : Page
    {
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        return Assert.Single(Descendants(window).OfType<T>());
    }

    private static async Task ChooseThemeAsync(SettingsPage page, AppTheme theme)
    {
        var option = Assert.Single(Descendants(page).OfType<RadioButton>(), button => Equals(button.Tag, theme));
        ((ISelectionItemProvider)new RadioButtonAutomationPeer(option)).Select();
        var viewModel = Assert.IsType<SettingsViewModel>(page.DataContext);
        await Assert.IsAssignableFrom<Task>(viewModel.ChangeThemeCommand.ExecutionTask);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    }

    private static CheckBox GetAutoRefreshOption(SettingsPage page) => Assert.Single(Descendants(page).OfType<CheckBox>());

    private static async Task ChooseAutoRefreshAsync(SettingsPage page, bool enabled)
    {
        var option = GetAutoRefreshOption(page);
        option.SetCurrentValue(ToggleButton.IsCheckedProperty, enabled);
        option.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        var viewModel = Assert.IsType<SettingsViewModel>(page.DataContext);
        await Assert.IsAssignableFrom<Task>(viewModel.ChangeAutoRefreshCommand.ExecutionTask);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    }

    private static Color AssertTheme(MainWindow window, SettingsPage page, AppTheme theme)
    {
        var selected = Assert.Single(Descendants(page).OfType<RadioButton>(), button => button.IsChecked == true);
        Assert.Equal(theme, selected.Tag);
        var pageColor = Assert.IsType<SolidColorBrush>(page.Background).Color;
        var windowPanel = Assert.IsType<DockPanel>(window.Content);
        Assert.Equal(pageColor, Assert.IsType<SolidColorBrush>(windowPanel.Background).Color);
        return pageColor;
    }

    private static async Task CheckAboutWindowAsync(MainWindow window, SettingsPage settings, Color theme)
    {
        var navigation = Assert.Single(Descendants(window).OfType<NavigationView>());
        var aboutItem = Assert.IsType<NavigationViewItem>(Assert.Single(navigation.FooterMenuItems));
        var check = window.Dispatcher.InvokeAsync(() =>
        {
            var dialog = Assert.Single(Application.Current.Windows.OfType<AboutWindow>());
            try
            {
                Assert.Same(window, dialog.Owner);
                Assert.True(dialog.IsVisible);
                Assert.False(window.IsActive);
                var panel = Assert.IsType<DockPanel>(dialog.Content);
                Assert.Equal(theme, Assert.IsType<SolidColorBrush>(panel.Background).Color);
                var text = Descendants(dialog).OfType<TextBlock>().Select(block => block.Text);
                Assert.Contains("WeatherStation", text);
                Assert.Contains($"Версия {dialog.DisplayVersion}", text);
                Assert.Contains("Текущая погода, прогноз и личный журнал наблюдений.", text);
            }
            finally
            {
                dialog.Close();
            }
        }, DispatcherPriority.ApplicationIdle);

        aboutItem.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        await check;
        Assert.Same(settings, await GetSettingsAsync(window));
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            yield return child;
            foreach (var descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }

    private sealed class TestWeatherClient : IWeatherClient
    {
        public Task<WeatherForecast> LoadAsync(City city, CancellationToken cancellationToken)
        {
            var forecast = new WeatherForecast(DateTimeOffset.UnixEpoch, "Europe/Moscow", 10, 60, 2, "Ясно",
                [.. Enumerable.Range(1, 7).Select(day => new ForecastDay(new DateOnly(2026, 11, day), 5, 10, "Ясно", 0))]);
            return Task.FromResult(forecast);
        }
    }
}
