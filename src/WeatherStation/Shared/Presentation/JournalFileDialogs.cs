using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace WeatherStation.Shared.Presentation;

internal interface IJournalFileDialogs
{
    string? ChooseExportFolder(Window owner, string? currentFolder);
    string? ChooseImportFile(Window owner);
    string? ChooseExportFile(Window owner, string? currentFolder, string suggestedName);
}

internal sealed class JournalFileDialogs : IJournalFileDialogs
{
    private const string JsonFilter = "Файлы JSON (*.json)|*.json";

    public string? ChooseExportFolder(Window owner, string? currentFolder)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Папка экспорта",
            InitialDirectory = ExistingFolder(currentFolder),
        };
        return dialog.ShowDialog(owner) == true ? dialog.FolderName : null;
    }

    public string? ChooseImportFile(Window owner)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Импорт журнала",
            Filter = JsonFilter,
        };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    public string? ChooseExportFile(Window owner, string? currentFolder, string suggestedName)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Экспорт журнала",
            FileName = suggestedName,
            DefaultExt = ".json",
            Filter = JsonFilter,
            InitialDirectory = ExistingFolder(currentFolder),
        };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    private static string ExistingFolder(string? path) => Directory.Exists(path) ? path : "";
}
