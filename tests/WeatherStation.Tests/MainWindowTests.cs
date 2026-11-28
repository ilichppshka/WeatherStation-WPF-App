using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using WeatherStation.Settings.Application;
using WeatherStation.Settings.Presentation;
using WeatherStation.Shell;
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
            using var firstHost = Program.CreateHost([], path);
            var firstWindow = await Program.ShowMainWindowAsync(app, firstHost.Services);
            var settings = await GetSettingsAsync(firstWindow);
            var light = AssertTheme(firstWindow, settings, AppTheme.Light);

            await ChooseThemeAsync(settings, AppTheme.Dark);
            var dark = AssertTheme(firstWindow, settings, AppTheme.Dark);
            Assert.NotEqual(light, dark);
            await CheckAboutWindowAsync(firstWindow, settings, dark);
            firstWindow.Close();

            using var secondHost = Program.CreateHost([], path);
            var secondWindow = await Program.ShowMainWindowAsync(app, secondHost.Services);
            settings = await GetSettingsAsync(secondWindow);
            Assert.Equal(dark, AssertTheme(secondWindow, settings, AppTheme.Dark));

            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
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
            directory.Delete();
        }
    }

    private static async Task<SettingsPage> GetSettingsAsync(MainWindow window)
    {
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        return Assert.Single(Descendants(window).OfType<SettingsPage>());
    }

    private static async Task ChooseThemeAsync(SettingsPage page, AppTheme theme)
    {
        var option = Assert.Single(Descendants(page).OfType<RadioButton>(), button => Equals(button.Tag, theme));
        ((ISelectionItemProvider)new RadioButtonAutomationPeer(option)).Select();
        var viewModel = Assert.IsType<SettingsViewModel>(page.DataContext);
        await Assert.IsAssignableFrom<Task>(viewModel.ChangeThemeCommand.ExecutionTask);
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
}
