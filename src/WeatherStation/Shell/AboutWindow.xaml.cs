using System.Reflection;
using System.Windows;
using Wpf.Ui.Controls;

namespace WeatherStation.Shell;

internal partial class AboutWindow : FluentWindow
{
    public AboutWindow()
    {
        InitializeComponent();
    }

    public string DisplayVersion { get; } = GetDisplayVersion();

    private static string GetDisplayVersion()
    {
        var assembly = typeof(AboutWindow).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        return version?.Split('+', 2)[0] ?? assembly.GetName().Version!.ToString();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
