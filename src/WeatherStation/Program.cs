using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using WeatherStation.Settings.Application;
using WeatherStation.Settings.Infrastructure;
using WeatherStation.Settings.Presentation;
using WeatherStation.Shared.Themes;

namespace WeatherStation;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        using var host = CreateHost(args);
        host.Start();
        try
        {
            var app = new App();
            app.InitializeComponent();
            app.Startup += async (_, _) => await ShowMainWindowAsync(app, host.Services);
            return app.Run();
        }
        finally
        {
            host.StopAsync().GetAwaiter().GetResult();
        }
    }

    internal static async Task<MainWindow> ShowMainWindowAsync(App app, IServiceProvider services)
    {
        await services.GetRequiredService<SettingsViewModel>().InitializeAsync();

        var window = services.GetRequiredService<MainWindow>();
        app.MainWindow = window;
        window.Show();
        return window;
    }

    internal static IHost CreateHost(string[] args, string? settingsPath = null)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.Services.AddSingleton<MainWindow>();
        builder.Services.AddTransient<SettingsPage>();
        builder.Services.AddSingleton<SettingsViewModel>();
        builder.Services.AddSingleton<ThemeService>();
        builder.Services.AddSingleton<IThemeSettingsStore>(_ =>
            new JsonThemeSettingsStore(settingsPath ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "WeatherStation",
                "settings.json")));
        return builder.Build();
    }
}
