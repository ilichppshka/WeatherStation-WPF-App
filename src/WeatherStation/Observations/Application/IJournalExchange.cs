namespace WeatherStation.Observations.Application;

internal interface IJournalExchange
{
    Task<JournalExportResult> ExportAsync(string path, CancellationToken cancellationToken = default);
    Task<JournalImportReport> ImportAsync(string path, IProgress<JournalImportProgress> progress, CancellationToken cancellationToken);
}
