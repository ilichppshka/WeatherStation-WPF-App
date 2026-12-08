using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using LiveChartsCore.Defaults;
using LiveChartsCore.Kernel;
using LiveChartsCore.Kernel.Sketches;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Drawing;
using LiveChartsCore.SkiaSharpView.Painting;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;
using WeatherStation.Cities.Domain;
using WeatherStation.Cities.Presentation;
using WeatherStation.Observations.Application;
using WeatherStation.Observations.Domain;
using WeatherStation.Observations.Presentation;
using WeatherStation.Sensors.Application;
using WeatherStation.Sensors.Domain;
using WeatherStation.Sensors.Presentation;
using WeatherStation.Settings.Application;
using WeatherStation.Settings.Presentation;
using WeatherStation.Shared.Presentation;
using WeatherStation.Shell;
using WeatherStation.Weather.Application;
using WeatherStation.Weather.Presentation;
using Xunit;
using NavigationView = Wpf.Ui.Controls.NavigationView;
using NavigationViewItem = Wpf.Ui.Controls.NavigationViewItem;

namespace WeatherStation.Tests;

public partial class MainWindowTests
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
            var fileDialogs = new TestJournalFileDialogs();
            using var firstHost = Program.CreateHost([], path, services =>
            {
                services.AddSingleton<IWeatherClient, TestWeatherClient>();
                services.AddSingleton<IJournalFileDialogs>(fileDialogs);
            });
            var firstWindow = await Program.ShowMainWindowAsync(app, firstHost.Services);
            await CheckCitySelectionAsync(firstWindow);
            await CheckSensorNavigationAsync(firstWindow, firstHost.Services.GetRequiredService<ISensorStore>());
            var lightChart = await CheckJournalNavigationAsync(firstWindow, firstHost.Services.GetRequiredService<ObservationJournal>(),
                firstHost.Services.GetRequiredService<IObservationStore>());
            await CheckAlertNavigationAsync(firstWindow, firstHost.Services);
            var settings = await GetSettingsAsync(firstWindow);
            var light = AssertTheme(firstWindow, settings, AppTheme.Light);
            firstWindow.ShowWeather();
            var restoredPage = await GetPageAsync<WeatherPage>(firstWindow);
            Assert.StartsWith("Казань", Assert.IsType<WeatherViewModel>(restoredPage.DataContext).CityName);
            settings = await GetSettingsAsync(firstWindow);

            await ChooseThemeAsync(settings, AppTheme.Dark);
            var dark = AssertTheme(firstWindow, settings, AppTheme.Dark);
            Assert.NotEqual(light, dark);
            firstWindow.ShowJournal();
            var darkJournal = await GetPageAsync<JournalPage>(firstWindow);
            await darkJournal.Loading;
            Assert.NotEqual(lightChart, await CheckChartAsync(darkJournal, 2, "°C"));
            await CheckJournalExchangeAsync(firstWindow, firstHost.Services, fileDialogs, directory.FullName);
            settings = await GetSettingsAsync(firstWindow);
            await ChooseAutoRefreshAsync(settings, true);
            Assert.True(GetAutoRefreshOption(settings).IsChecked);
            Assert.Equal(directory.FullName, Assert.IsType<SettingsViewModel>(settings.DataContext).ExportFolderDisplay);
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
            directory.Delete(recursive: true);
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

    private static async Task CheckSensorNavigationAsync(MainWindow window, ISensorStore store)
    {
        var navigation = window.Navigation;
        var sensors = Assert.Single(navigation.MenuItems.OfType<NavigationViewItem>(), item => Equals(item.Content, "Датчики"));
        Assert.Same(typeof(SensorsPage), sensors.TargetPageType);
        Assert.True(navigation.Navigate(typeof(SensorsPage)));
        var page = await GetPageAsync<SensorsPage>(window);
        await page.Loading;
        var model = Assert.IsType<SensorsViewModel>(page.DataContext);
        var token = TestContext.Current.CancellationToken;
        await store.TryAddAsync(new(3, ObservationMetric.Humidity), null, token);
        await model.LoadAsync();
        model.Selected = Assert.Single(model.Items);
        var delete = Assert.Single(Descendants(page).OfType<Button>(), button => Equals(button.Content, "Удалить"));
        foreach (var choice in new[] { Wpf.Ui.Controls.MessageBoxButton.Close, Wpf.Ui.Controls.MessageBoxButton.Primary })
        {
            var close = window.Dispatcher.InvokeAsync(() =>
            {
                var dialog = Assert.Single(Application.Current.Windows.OfType<Wpf.Ui.Controls.MessageBox>());
                try
                {
                    Assert.Equal("Удалить датчик?", dialog.Title);
                }
                finally
                {
                    dialog.TemplateButtonCommand.Execute(choice);
                }
            }, DispatcherPriority.ApplicationIdle);
            delete.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await close;
            await page.Deleting;
            if (choice == Wpf.Ui.Controls.MessageBoxButton.Close)
            {
                Assert.Single(model.Items);
            }
        }

        Assert.Empty(model.Items);

        var alerts = Assert.Single(navigation.MenuItems.OfType<NavigationViewItem>(), item => Equals(item.Content, "Предупреждения"));
        Assert.Same(typeof(AlertsPage), alerts.TargetPageType);
        Assert.True(navigation.Navigate(typeof(AlertsPage)));
        await GetPageAsync<AlertsPage>(window);
    }

    private static async Task CheckAlertNavigationAsync(MainWindow window, IServiceProvider services)
    {
        var token = TestContext.Current.CancellationToken;
        var sensors = services.GetRequiredService<ISensorStore>();
        await sensors.TryAddAsync(new(1, ObservationMetric.Temperature), new(ThresholdDirection.AtMost, 0), token);
        var journal = services.GetRequiredService<ObservationJournal>();
        await journal.AddManualAsync(new(1, DateTimeOffset.UtcNow, new(-2, null, null), "Тест предупреждения", []), token);

        var journalView = services.GetRequiredService<JournalViewModel>();
        Assert.Equal(3, journalView.CityFilter?.Value);
        var filters = (journalView.CityFilter, journalView.SourceFilter, journalView.SearchText, journalView.SelectedTabIndex);
        window.ShowAlerts();
        var page = await GetPageAsync<AlertsPage>(window);
        await page.Loading;
        var alerts = Assert.IsType<AlertsViewModel>(page.DataContext);
        var alert = Assert.Single(alerts.Items);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.Single(Descendants(page).OfType<Button>(), button => Equals(button.Content, "Открыть наблюдение"))
            .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        await page.Opening;
        var details = await GetPageAsync<ObservationDetailsPage>(window);
        Assert.Equal(alert.Entry.ObservationId, journalView.Details?.Observation.Id);
        Assert.Equal(1, journalView.Details?.Observation.Data.CityId);
        Assert.Equal(filters, (journalView.CityFilter, journalView.SourceFilter, journalView.SearchText, journalView.SelectedTabIndex));
        Assert.Single(Descendants(details).OfType<Button>(), button => Equals(button.Content, "К предупреждениям"))
            .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        page = await GetPageAsync<AlertsPage>(window);
        await page.Loading;
        alerts = Assert.IsType<AlertsViewModel>(page.DataContext);
        Assert.Equal(alert, Assert.Single(alerts.Items));

        await services.GetRequiredService<IObservationStore>().DeleteAsync(alert.Entry.ObservationId, token);
        Assert.Single(Descendants(page).OfType<Button>(), button => Equals(button.Content, "Открыть наблюдение"))
            .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        await page.Opening;
        Assert.Empty(alerts.Items);
        Assert.Equal("Связанное наблюдение больше не существует.", alerts.Status);
    }

    private static async Task<SettingsPage> GetSettingsAsync(MainWindow window)
    {
        if (!Descendants(window).OfType<SettingsPage>().Any())
        {
            Assert.Single(Descendants(window).OfType<NavigationView>()).Navigate(typeof(SettingsPage));
        }

        return await GetPageAsync<SettingsPage>(window);
    }

    private static async Task<SKColor> CheckJournalNavigationAsync(MainWindow window, ObservationJournal journal, IObservationStore store)
    {
        var token = TestContext.Current.CancellationToken;
        var observedAt = new DateTimeOffset(DateTime.Today.AddHours(8).AddSeconds(23)).ToOffset(TimeSpan.FromHours(10));
        await journal.AddManualAsync(new(5, observedAt, new(null, 60, null), "Вечер", []), token);
        await journal.SaveWeatherAsync(3, observedAt, new(-6, null, 2), token);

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
        var saved = Assert.IsType<JournalEntry>(await store.FindAsync(id, token));
        var addedAt = Assert.IsType<DateTimeOffset>(saved.Observation.AddedAt);
        var addedAtText = $"Добавлено в журнал — {addedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss 'UTC'zzz", JournalRow.Culture)}";

        foreach (var source in new[] { "Ручной замер", "Open-Meteo" })
        {
            page = await GetPageAsync<JournalPage>(window);
            await page.Loading;
            viewModel.Selected = Assert.Single(viewModel.Entries, row => row.Source == source);
            Assert.Single(Descendants(page).OfType<Button>(), button => Equals(button.Content, "Подробнее"))
                .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var details = await GetPageAsync<ObservationDetailsPage>(window);
            var text = Descendants(details).OfType<TextBlock>().Where(block => block.IsVisible).Select(block => block.Text).ToArray();
            Assert.Contains($"Источник — {source}", text);
            Assert.Contains(observedAt.ToString("dd.MM.yyyy HH:mm:ss 'UTC'zzz", JournalRow.Culture), text);
            if (source == "Ручной замер")
            {
                Assert.Contains(addedAtText, text);
            }
            else
            {
                Assert.DoesNotContain(text, line => line.StartsWith("Добавлено в журнал", StringComparison.Ordinal));
            }

            Assert.Contains(text, line => line.Contains("Нет данных", StringComparison.Ordinal));
            Assert.Single(Descendants(details).OfType<Button>(), button => Equals(button.Content, "К журналу"))
                .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }

        var chartColor = await CheckJournalTabsAsync(await GetPageAsync<JournalPage>(window), journal, observedAt);
        window.ShowWeather();
        var weather = await GetPageAsync<WeatherPage>(window);
        Assert.StartsWith("Казань", Assert.IsType<WeatherViewModel>(weather.DataContext).CityName);
        return chartColor;
    }

    private static async Task<SKColor> CheckJournalTabsAsync(JournalPage page, ObservationJournal journal, DateTimeOffset observedAt)
    {
        await page.Loading;
        var view = Assert.IsType<JournalViewModel>(page.DataContext);
        Assert.Equal(0, page.JournalTabs.SelectedIndex);
        view.SourceFilter = Assert.Single(view.SourceOptions, option => option.Label == "Ручной замер");
        await view.RefreshAsync();
        Assert.Equal(5, Assert.Single(view.Entries).Observation.Data.CityId);
        view.SearchText = "Ещё не применено";
        view.OldestFirst = true;
        view.GroupByCity = true;

        page.JournalTabs.SetCurrentValue(Selector.SelectedIndexProperty, 1);
        await view.ViewLoading;
        Assert.Null(view.Chart.CityId);
        Assert.Equal("Выберите город.", view.Chart.Status);
        var kazan = Assert.Single(view.CityOptions, option => option.Value == 3);
        page.CitySelector.SetCurrentValue(Selector.SelectedItemProperty, kazan);
        await view.ViewLoading;
        Assert.Equal(3, view.Chart.CityId);
        page.JournalTabs.SetCurrentValue(Selector.SelectedIndexProperty, 0);
        await view.ViewLoading;
        Assert.Equal(3, view.CityFilter?.Value);
        Assert.Empty(view.Entries);
        Assert.Equal("Ручной замер", view.SourceFilter?.Label);
        Assert.Equal("Ещё не применено", view.SearchText);
        Assert.True(view.OldestFirst);
        Assert.True(view.GroupByCity);

        page.CitySelector.SetCurrentValue(Selector.SelectedItemProperty, view.CityOptions[0]);
        await view.ViewLoading;
        Assert.Equal(5, Assert.Single(view.Entries).Observation.Data.CityId);
        page.CitySelector.SetCurrentValue(Selector.SelectedItemProperty, kazan);
        await view.ViewLoading;
        await view.ResetFiltersCommand.ExecuteAsync(null);
        Assert.Equal(3, Assert.Single(view.Entries).Observation.Data.CityId);
        Assert.Equal(kazan, page.CitySelector.SelectedItem);
        Assert.Empty(view.SearchText);

        await journal.AddManualAsync(new(3, observedAt.AddHours(10), new(-4, 0, null), "", []), TestContext.Current.CancellationToken);
        page.JournalTabs.SetCurrentValue(Selector.SelectedIndexProperty, 1);
        await view.ViewLoading;
        var lightChart = await CheckChartAsync(page, 2, "°C");

        var humidity = Assert.Single(view.Chart.MetricOptions, option => option.Unit == "%");
        view.Chart.Metric = humidity;
        await view.Chart.Loading;
        await CheckChartAsync(page, 1, "%");
        view.Chart.Metric = view.Chart.MetricOptions[0];
        await view.Chart.Loading;
        return lightChart;
    }

    private static async Task<SKColor> CheckChartAsync(JournalPage page, int count, string unit)
    {
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var chart = Assert.Single(Descendants(page).OfType<ObservationChartView>());
        Assert.True(chart.IsVisible);
        var surface = Assert.IsType<SolidColorBrush>(page.FindResource("WeatherStationSurfaceBrush"));
        Assert.Equal(surface.Color, Assert.IsType<SolidColorBrush>(chart.Background).Color);
        var series = Assert.IsType<LineSeries<DateTimePoint>>(Assert.Single(chart.Series));
        Assert.IsType<LinearGradientPaint>(series.Fill);
        Assert.Equal(0, series.LineSmoothness);
        Assert.True(series.GeometrySize > 0);
        var yAxis = Assert.Single(chart.YAxes);
        Assert.Equal(unit, yAxis.Name);
        Assert.Equal(series.Pivot, yAxis.MinLimit);
        if (unit == "%")
        {
            Assert.Equal(0d, yAxis.MinLimit);
            Assert.InRange(yAxis.MaxLimit.GetValueOrDefault(), 0.1, 100);
        }

        var values = Assert.IsAssignableFrom<IReadOnlyCollection<DateTimePoint>>(series.Values);
        Assert.Equal(count, values.Count);
        Assert.All(values, value => Assert.True(series.Pivot <= value.Value));
        Assert.Equal(count, values.Select(value => value.DateTime).Distinct().Count());

        await MeasureChartAsync(chart, series);
        foreach (var value in values)
        {
            var pixels = chart.ScaleDataToPixels(new(value.DateTime.Ticks, value.Value.GetValueOrDefault()));
            var point = Assert.Single(chart.GetPointsAt(pixels, FindingStrategy.CompareAllTakeClosest));
            Assert.Equal(value.DateTime.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss", JournalRow.Culture),
                series.GetSecondaryToolTipText(point));
            Assert.Equal(JournalRow.FormatValue(value.Value, unit), series.GetPrimaryToolTipText(point));
        }

        return Assert.IsType<SolidColorPaint>(series.Stroke).Color;
    }

    private static async Task MeasureChartAsync(ObservationChartView chart, LineSeries<DateTimePoint> series)
    {
        var measured = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        chart.UpdateStarted += OnMeasured;
        try
        {
            chart.UpdateLayout();
            // LiveCharts may defer measuring until the canvas draws a frame. Supply one even without a desktop frame.
            using var bitmap = new SKBitmap(1, 1);
            using var canvas = new SKCanvas(bitmap);
            chart.CoreCanvas.DrawFrame(new SkiaSharpDrawingContext(chart.CoreCanvas, canvas, SKColors.Transparent));
            chart.CoreChart.Update(new ChartUpdateParams { IsAutomaticUpdate = false, Throttling = false });
            await measured.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        }
        finally
        {
            chart.UpdateStarted -= OnMeasured;
        }

        void OnMeasured(IChartView view)
        {
            if (chart.CoreChart.DrawMarginSize is { Width: > 0, Height: > 0 } && chart.CoreChart.Series.Contains(series))
            {
                measured.TrySetResult();
            }
        }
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
