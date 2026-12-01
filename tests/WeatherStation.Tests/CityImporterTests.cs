using System.IO;
using WeatherStation.Cities.Application;
using WeatherStation.Cities.Infrastructure;
using WeatherStation.Core.Persistence;
using Xunit;

namespace WeatherStation.Tests;

public sealed class CityImporterTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("weatherstation-import-");

    [Fact]
    public async Task RepeatedImportSkipsDuplicatesAndReportsFailureOfOnePage()
    {
        var token = TestContext.Current.CancellationToken;
        using var databases = NewDatabaseFactory();
        var catalog = new SqliteCityCatalog(databases);
        var source = new TestSource((page, _) => page.Article == "first"
            ? Task.FromException<CitySourceResult>(new CityImportSourceException("Таблица не найдена."))
            : Task.FromResult(new CitySourceResult([new("Иннополис", page.Region, 55.75, 48.75)], ["Нет координат."])));
        var importer = new CityImporter(source, catalog);
        var progress = new ProgressRecorder();

        var first = await importer.ImportAsync(progress, token);
        Assert.Equal(1, first.Added);
        Assert.Equal(1, first.Skipped);
        Assert.Equal(["Московская область: Таблица не найдена.", "Республика Татарстан: Нет координат."], first.Details);
        Assert.Equal([1, 2], progress.Updates.Select(update => update.Current));

        var id = Assert.Single(await catalog.SearchAsync("Иннополис", token)).Id;
        var repeated = await importer.ImportAsync(progress, token);
        Assert.Equal(0, repeated.Added);
        Assert.Equal(2, repeated.Skipped);
        Assert.Equal(id, Assert.Single(await catalog.SearchAsync("Иннополис", token)).Id);
    }

    [Fact]
    public async Task CancellationKeepsTheCommittedPage()
    {
        var token = TestContext.Current.CancellationToken;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var databases = NewDatabaseFactory();
        var catalog = new SqliteCityCatalog(databases);
        var source = new TestSource((page, pageToken) =>
        {
            if (page.Article == "second")
            {
                cancellation.Cancel();
                pageToken.ThrowIfCancellationRequested();
            }

            return Task.FromResult(new CitySourceResult([new("Коломна", page.Region, 55.08, 38.79)], []));
        });

        var report = await new CityImporter(source, catalog).ImportAsync(new ProgressRecorder(), cancellation.Token);

        Assert.True(report.Cancelled);
        Assert.Equal(1, report.Added);
        Assert.Single(await catalog.SearchAsync("Коломна", token));
    }

    public void Dispose() => _directory.Delete(recursive: true);

    private DatabaseFactory NewDatabaseFactory() => new(Path.Combine(_directory.FullName, "cities.db"));

    private sealed class TestSource(Func<CityImportPage, CancellationToken, Task<CitySourceResult>> load) : ICityImportSource
    {
        public IReadOnlyList<CityImportPage> Pages { get; } =
            [new("Московская область", "first"), new("Республика Татарстан", "second")];

        public Task<CitySourceResult> LoadAsync(CityImportPage page, CancellationToken cancellationToken) =>
            load(page, cancellationToken);
    }

    private sealed class ProgressRecorder : IProgress<CityImportProgress>
    {
        public List<CityImportProgress> Updates { get; } = [];

        public void Report(CityImportProgress value) => Updates.Add(value);
    }
}
