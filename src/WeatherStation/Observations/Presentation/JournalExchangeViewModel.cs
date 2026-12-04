using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WeatherStation.Observations.Application;

namespace WeatherStation.Observations.Presentation;

internal sealed partial class JournalExchangeViewModel(IJournalExchange exchange) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart))]
    public partial bool IsBusy { get; private set; }

    [ObservableProperty]
    public partial bool IsImporting { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReading), nameof(ProgressMaximum), nameof(Processed))]
    public partial JournalImportProgress Progress { get; private set; }

    [ObservableProperty]
    public partial string? Status { get; private set; }

    [ObservableProperty]
    public partial string? Error { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<string> RowErrors { get; private set; } = [];

    public bool CanStart => !IsBusy;
    public bool IsReading => Progress.Total is null;
    public int ProgressMaximum => Math.Max(1, Progress.Total.GetValueOrDefault());
    public int Processed => Progress.Processed;
    internal bool NeedsRefresh { get; private set; }

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task ImportAsync(string path, CancellationToken cancellationToken)
    {
        Start("Чтение файла…");
        Progress = new(0, null);
        IsImporting = true;
        try
        {
            var report = await exchange.ImportAsync(path, new Progress<JournalImportProgress>(UpdateProgress), cancellationToken);
            NeedsRefresh |= report.Added > 0;
            RowErrors = report.Errors;
            var outcome = report.Cancelled ? "Импорт отменён." : "Импорт завершён.";
            Status = $"{outcome} Добавлено: {report.Added}. Дублей: {report.Duplicates}. Ошибок: {report.Errors.Count}.";
        }
        catch (JournalFileException exception)
        {
            Status = null;
            Error = exception.Message;
        }
        finally
        {
            IsImporting = false;
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ExportAsync(string path)
    {
        Start("Экспорт журнала…");
        try
        {
            var result = await exchange.ExportAsync(path);
            Status = $"Экспортировано записей: {result.Count}.{Environment.NewLine}{result.Path}";
        }
        catch (Exception exception) when (exception is JournalFileException or ObservationException)
        {
            Status = null;
            Error = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Start(string status)
    {
        IsBusy = true;
        Status = status;
        Error = null;
        RowErrors = [];
    }

    private void UpdateProgress(JournalImportProgress progress)
    {
        if (IsImporting)
        {
            Progress = progress;
            Status = progress.Total is { } total ? $"Обработано {progress.Processed} из {total}" : "Чтение файла…";
        }
    }
}
