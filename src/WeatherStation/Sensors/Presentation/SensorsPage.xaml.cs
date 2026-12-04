using System.Windows;
using WeatherStation.Sensors.Application;
using MessageBox = Wpf.Ui.Controls.MessageBox;

namespace WeatherStation.Sensors.Presentation;

internal partial class SensorsPage
{
    private readonly SensorsViewModel _viewModel;

    public SensorsPage(SensorsViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
    }

    internal Task Loading { get; private set; } = Task.CompletedTask;
    internal Task Deleting { get; private set; } = Task.CompletedTask;

    private void OnLoaded(object sender, RoutedEventArgs e) => Loading = _viewModel.LoadAsync();

    private async void OnAdd(object sender, RoutedEventArgs e) => await ShowEditorAsync(null);

    private async void OnEdit(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Selected is { } selected)
        {
            await ShowEditorAsync(selected.Entry);
        }
    }

    private async Task ShowEditorAsync(SensorEntry? entry)
    {
        var editor = await _viewModel.CreateEditorAsync(entry);
        if (editor is null || !IsLoaded || Window.GetWindow(this) is not { } owner)
        {
            return;
        }

        if (new SensorEditorWindow(editor) { Owner = owner }.ShowDialog() is true)
        {
            await _viewModel.LoadAsync();
        }
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Selected is { } selected)
        {
            Deleting = DeleteAsync(selected);
        }
    }

    private async Task DeleteAsync(SensorListItem selected)
    {
        var box = new MessageBox
        {
            Owner = Window.GetWindow(this),
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Title = "Удалить датчик?",
            Content = $"{selected.Metric} · {selected.City}",
            PrimaryButtonText = "Удалить",
            CloseButtonText = "Отмена",
        };
        if (await box.ShowDialogAsync() == Wpf.Ui.Controls.MessageBoxResult.Primary)
        {
            await _viewModel.DeleteAsync(selected.Entry.Key);
        }
    }
}
