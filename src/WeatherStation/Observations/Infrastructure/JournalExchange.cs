using System.IO;
using Newtonsoft.Json.Linq;
using WeatherStation.Observations.Application;

namespace WeatherStation.Observations.Infrastructure;

internal sealed class JournalExchange(IJournalTransferStore store) : IJournalExchange
{
    public async Task<JournalImportReport> ImportAsync(string path, IProgress<JournalImportProgress> progress, CancellationToken cancellationToken)
    {
        var added = 0;
        var duplicates = 0;
        var errors = new List<string>();
        try
        {
            progress.Report(new(0, null));
            var rows = await ReadFileAsync(path, cancellationToken).ConfigureAwait(false);
            progress.Report(new(0, rows.Count));
            for (var index = 0; index < rows.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var row = rows[index];
                    var id = JournalJson.ReadId(row);
                    if (await store.ContainsAsync(id, cancellationToken).ConfigureAwait(false)
                        || !await store.TryRestoreAsync(JournalJson.ReadEntry(row, id), cancellationToken).ConfigureAwait(false))
                    {
                        duplicates++;
                    }
                    else
                    {
                        added++;
                    }
                }
                catch (Exception exception) when (exception is JournalFileException or ObservationException)
                {
                    errors.Add($"Запись {index + 1}: {exception.Message}");
                }

                progress.Report(new(index + 1, rows.Count));
            }

            return new(added, duplicates, false, errors.AsReadOnly());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new(added, duplicates, true, errors.AsReadOnly());
        }
    }

    public async Task<JournalExportResult> ExportAsync(string path, CancellationToken cancellationToken = default)
    {
        var entries = await store.ReadAllAsync(cancellationToken).ConfigureAwait(false);
        string? temporaryPath = null;
        try
        {
            var destination = Path.GetFullPath(path);
            var temporary = Path.Combine(Path.GetDirectoryName(destination)!, Path.GetRandomFileName());
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                bufferSize: 4096, useAsync: true))
            {
                temporaryPath = temporary;
                await JournalJson.WriteAsync(stream, entries, cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, destination, overwrite: true);
            temporaryPath = null;
            return new JournalExportResult(destination, entries.Count);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            throw new JournalFileException($"Не удалось сохранить журнал. {exception.Message}", exception);
        }
        finally
        {
            if (temporaryPath is not null)
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // Keep the original export error if cleanup also fails.
                }
            }
        }
    }

    private static async Task<JArray> ReadFileAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                bufferSize: 4096, useAsync: true);
            return await JournalJson.ReadAsync(stream, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            throw new JournalFileException($"Не удалось открыть файл журнала. {exception.Message}", exception);
        }
    }
}
