using System.IO;
using System.Net.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using WeatherStation.Cities.Application;
using WeatherStation.Cities.Infrastructure;
using WeatherStation.Cities.Presentation;
using WeatherStation.Core.Persistence;
using WeatherStation.Observations.Application;
using WeatherStation.Observations.Infrastructure;
using WeatherStation.Observations.Presentation;
using WeatherStation.Sensors.Application;
using WeatherStation.Sensors.Infrastructure;
using WeatherStation.Sensors.Presentation;
using WeatherStation.Settings.Application;
using WeatherStation.Settings.Infrastructure;
using WeatherStation.Settings.Presentation;
using WeatherStation.Shared.Presentation;
using WeatherStation.Shared.Themes;
using WeatherStation.Weather.Application;
using WeatherStation.Weather.Infrastructure;
using WeatherStation.Weather.Presentation;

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

    internal static IHost CreateHost(string[] args, string? settingsPath = null, Action<IServiceCollection>? configure = null)
    {
        var settingsFile = Path.GetFullPath(settingsPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WeatherStation", "settings.json"));
        var databaseFile = Path.Combine(Path.GetDirectoryName(settingsFile)!, "weatherstation.db");
        var builder = Host.CreateApplicationBuilder(args);
        builder.Services.AddSingleton(services => new MainWindow(services, services.GetRequiredService<JournalViewModel>()));
        builder.Services.AddTransient<CitiesPage>();
        builder.Services.AddTransient<JournalPage>();
        builder.Services.AddTransient<ObservationDetailsPage>();
        builder.Services.AddTransient<WeatherPage>();
        builder.Services.AddTransient<SettingsPage>();
        builder.Services.AddTransient<SensorsPage>();
        builder.Services.AddTransient<AlertsPage>();
        builder.Services.AddTransient<SensorsViewModel>();
        builder.Services.AddTransient<AlertsViewModel>();
        builder.Services.AddSingleton<CitiesViewModel>();
        builder.Services.AddSingleton<JournalViewModel>();
        builder.Services.AddSingleton<ObservationChartViewModel>();
        builder.Services.AddSingleton<WeatherViewModel>();
        builder.Services.AddSingleton<SettingsViewModel>();
        builder.Services.AddSingleton<ThemeService>();
        builder.Services.AddSingleton<ISettingsStore>(_ => new JsonSettingsStore(settingsFile));
        builder.Services.AddSingleton<IJournalFileDialogs, JournalFileDialogs>();
        builder.Services.AddSingleton(_ => new DatabaseFactory(databaseFile));
        builder.Services.AddSingleton<ICityCatalog, SqliteCityCatalog>();
        builder.Services.AddSingleton<SqliteObservationStore>();
        builder.Services.AddSingleton<IObservationStore>(services => services.GetRequiredService<SqliteObservationStore>());
        builder.Services.AddSingleton<IJournalTransferStore>(services => services.GetRequiredService<SqliteObservationStore>());
        builder.Services.AddSingleton<IJournalExchange, JournalExchange>();
        builder.Services.AddSingleton<SqliteSensorStore>();
        builder.Services.AddSingleton<ISensorStore>(services => services.GetRequiredService<SqliteSensorStore>());
        builder.Services.AddSingleton<IAlertHistory>(services => services.GetRequiredService<SqliteSensorStore>());
        builder.Services.AddSingleton<ObservationJournal>();
        builder.Services.AddSingleton<ObservationChartQuery>();
        builder.Services.AddSingleton<ICityImportSource, WikipediaCitySource>();
        builder.Services.AddSingleton<CityImporter>();
        builder.Services.AddSingleton(_ => new HttpClient { Timeout = TimeSpan.FromSeconds(15) });
        builder.Services.AddSingleton<IWeatherClient, OpenMeteoClient>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<WeatherSession>();
        configure?.Invoke(builder.Services);
        return builder.Build();
    }
}
