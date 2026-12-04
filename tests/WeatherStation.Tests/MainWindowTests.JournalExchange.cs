using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using WeatherStation.Observations.Application;
using WeatherStation.Observations.Domain;
using WeatherStation.Observations.Infrastructure;
using WeatherStation.Observations.Presentation;
using WeatherStation.Settings.Presentation;
using WeatherStation.Shared.Presentation;
using Xunit;

namespace WeatherStation.Tests;

public partial class MainWindowTests
{
    private static async Task CheckJournalExchangeAsync(MainWindow window, IServiceProvider services, TestJournalFileDialogs dialogs, string folder)
    {
        await CheckExportFolderAsync(window, dialogs, folder);
        window.ShowJournal();
        var page = await GetPageAsync<JournalPage>(window);
        await page.Loading;
        var journal = Assert.IsType<JournalViewModel>(page.DataContext);
        var token = TestContext.Current.CancellationToken;
        var observations = services.GetRequiredService<IObservationStore>();
        var original = (await observations.ListAsync(new(CityId: 3), token))[0].Observation;
        await services.GetRequiredService<ObservationJournal>().EditAsync(original.Id,
            original.Data with { Tags = ["Проверка обмена"] }, token);
        journal.SelectedTabIndex = 0;
        await journal.LoadAsync();
        journal.TagFilter = Assert.Single(journal.TagOptions, option => option.Value == "Проверка обмена");
        journal.GroupByCity = true;
        journal.OldestFirst = true;
        await journal.RefreshAsync();
        Assert.Equal(original.Id, Assert.Single(journal.Entries).Observation.Id);
        journal.SearchText = "Черновой поиск";
        var all = await observations.ListAsync(new(), token);

        var exportFolder = Directory.CreateDirectory(Path.Combine(folder, "alternate"));
        var exportPath = Path.Combine(exportFolder.FullName, "journal.json");
        await WithExchangeOpenAsync(page, async dialog =>
        {
            var model = Assert.IsType<JournalExchangeViewModel>(dialog.DataContext);
            Click(dialog, "Экспортировать весь журнал");
            Assert.Null(model.ExportCommand.ExecutionTask);
            Assert.Equal(folder, dialogs.OfferedExportFolder);
            dialogs.ExportFile = exportPath;
            Click(dialog, "Экспортировать весь журнал");
            await Assert.IsAssignableFrom<Task>(model.ExportCommand.ExecutionTask);
            Assert.Contains($"Экспортировано записей: {all.Count}.", model.Status, StringComparison.Ordinal);
            Assert.Contains(exportPath, model.Status, StringComparison.Ordinal);
        });
        await using (var file = File.OpenRead(exportPath))
        {
            var exportedIds = (await JournalJson.ReadAsync(file, token)).Select(JournalJson.ReadEntry).Select(row => row.Id).ToHashSet();
            Assert.True(exportedIds.SetEquals(all.Select(entry => entry.Observation.Id)));
        }

        var importPath = Path.Combine(folder, "import.json");
        var now = DateTimeOffset.UtcNow;
        var added = new JournalTransferEntry(Guid.NewGuid(), new("Казань", "Республика Татарстан", 55.8, 49.1),
            now, ObservationSource.Manual, new(-8, null, null), "", ["Проверка обмена", "Новый тег"]);
        var other = added with { Id = Guid.NewGuid(), City = new("Мирный", "Архангельская область", 62.7, 40.3) };
        await using (var file = File.Create(importPath))
        {
            await JournalJson.WriteAsync(file, [added, other], token);
        }

        journal.SelectedTabIndex = 1;
        await journal.ViewLoading;
        await WithExchangeOpenAsync(page, async dialog =>
        {
            var model = Assert.IsType<JournalExchangeViewModel>(dialog.DataContext);
            dialogs.ImportFile = Path.Combine(folder, "missing.json");
            Click(dialog, "Импортировать JSON");
            await Assert.IsAssignableFrom<Task>(model.ImportCommand.ExecutionTask);
            Assert.StartsWith("Не удалось открыть файл журнала.", model.Error);
            dialogs.ImportFile = importPath;
            Click(dialog, "Импортировать JSON");
            await Assert.IsAssignableFrom<Task>(model.ImportCommand.ExecutionTask);
            Assert.Equal("Импорт завершён. Добавлено: 2. Дублей: 0. Ошибок: 0.", model.Status);
            Assert.Null(model.Error);
        });

        Assert.Equal(3, journal.CityFilter?.Value);
        var chart = Assert.IsType<ObservationChartData>(journal.Chart.Data);
        Assert.Contains(chart.Points, point => point.Value == -8 && point.ObservedAt.UtcTicks == now.UtcTicks);
        journal.SelectedTabIndex = 0;
        await journal.ViewLoading;
        Assert.Equal("Черновой поиск", journal.SearchText);
        Assert.Equal("Проверка обмена", journal.TagFilter?.Value);
        Assert.True(journal.OldestFirst);
        Assert.True(journal.GroupByCity);
        Assert.Equal(2, journal.Count);
        Assert.Equal((original.Data.Measurements.Temperature - 8) / 2, journal.AverageTemperature);
        Assert.Contains(journal.CityOptions, option => option.Label.Contains("Мирный", StringComparison.Ordinal));
        Assert.Contains(journal.TagOptions, option => option.Value == "Новый тег");
    }

    private static async Task CheckExportFolderAsync(MainWindow window, TestJournalFileDialogs dialogs, string folder)
    {
        var settings = await GetSettingsAsync(window);
        var model = Assert.IsType<SettingsViewModel>(settings.DataContext);
        dialogs.ExportFolder = folder;
        Click(settings, "Выбрать");
        var save = Assert.IsAssignableFrom<Task>(model.ChangeExportFolderCommand.ExecutionTask);
        await save;
        Assert.Equal(folder, model.ExportFolderDisplay);
        Assert.Contains(Descendants(settings).OfType<TextBlock>(), text => text.Text == folder);

        dialogs.ExportFolder = null;
        Click(settings, "Выбрать");
        Assert.Same(save, model.ChangeExportFolderCommand.ExecutionTask);

        using (File.Open(Path.Combine(folder, "settings.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            dialogs.ExportFolder = Path.GetTempPath();
            Click(settings, "Выбрать");
            await Assert.IsAssignableFrom<Task>(model.ChangeExportFolderCommand.ExecutionTask);
            Assert.Equal(folder, model.ExportFolderDisplay);
            Assert.StartsWith("Не удалось сохранить папку экспорта.", model.SaveError);
        }
    }

    private static async Task WithExchangeOpenAsync(JournalPage page, Func<JournalExchangeWindow, Task> action)
    {
        var exchange = page.Dispatcher.InvokeAsync(async () =>
        {
            var dialog = Assert.Single(System.Windows.Application.Current.Windows.OfType<JournalExchangeWindow>());
            try
            {
                await action(dialog);
            }
            finally
            {
                dialog.Close();
            }
        }, DispatcherPriority.ApplicationIdle).Task.Unwrap();

        Click(page, "Импорт и экспорт");
        await exchange;
        await page.Exchanging;
    }

    private static void Click(DependencyObject root, string caption) =>
        Assert.Single(Descendants(root).OfType<Button>(), button => Equals(button.Content, caption))
            .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private sealed class TestJournalFileDialogs : IJournalFileDialogs
    {
        public string? ExportFolder { get; set; }
        public string? ExportFile { get; set; }
        public string? ImportFile { get; set; }
        public string? OfferedExportFolder { get; private set; }

        public string? ChooseExportFolder(Window owner, string? currentFolder) => ExportFolder;
        public string? ChooseImportFile(Window owner) => ImportFile;
        public string? ChooseExportFile(Window owner, string? currentFolder, string suggestedName)
        {
            OfferedExportFolder = currentFolder;
            return ExportFile;
        }
    }
}
