namespace WeatherStation.Cities.Application;

internal sealed class CityImporter(ICityImportSource source, ICityCatalog catalog)
{
    public async Task<CityImportReport> ImportAsync(IProgress<CityImportProgress> progress, CancellationToken cancellationToken)
    {
        var added = 0;
        var skipped = 0;
        var details = new List<string>();
        try
        {
            for (var index = 0; index < source.Pages.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var page = source.Pages[index];
                progress.Report(new CityImportProgress(page.Region, index + 1, source.Pages.Count));

                try
                {
                    var result = await source.LoadAsync(page, cancellationToken).ConfigureAwait(false);
                    var inserted = await catalog.AddAsync(result.Cities, cancellationToken).ConfigureAwait(false);
                    added += inserted;
                    skipped += result.Cities.Count - inserted + result.Skipped.Count;
                    details.AddRange(result.Skipped.Select(reason => $"{page.Region}: {reason}"));
                }
                catch (Exception exception) when (exception is CityImportSourceException or CityCatalogException)
                {
                    details.Add($"{page.Region}: {exception.Message}");
                }
            }

            return new CityImportReport(added, skipped, false, details);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new CityImportReport(added, skipped, true, details);
        }
    }
}

internal sealed record CityImportProgress(string Region, int Current, int Total);

internal sealed record CityImportReport(int Added, int Skipped, bool Cancelled, IReadOnlyList<string> Details);
