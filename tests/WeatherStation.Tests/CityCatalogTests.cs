using System.IO;
using WeatherStation.Cities.Application;
using WeatherStation.Cities.Infrastructure;
using Xunit;

namespace WeatherStation.Tests;

public sealed class CityCatalogTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("weatherstation-cities-");

    [Fact]
    public async Task SeedAndImportedCitiesKeepTheirIdsAcrossRestarts()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var path = Path.Combine(_directory.FullName, "cities.db");
        using var firstCatalog = new SqliteCityCatalog(path);
        var seededCities = await firstCatalog.SearchAsync("", cancellationToken);
        Assert.Equal(5, seededCities.Count);

        CityCandidate[] cities =
        [
            new("Казань", "Республика Татарстан", 55.8, 49.1),
            new("Мирный", "Республика Саха", 62.5, 113.9),
            new("Мирный", "Архангельская область", 62.7, 40.3)
        ];
        Assert.Equal(2, await firstCatalog.AddAsync(cities, cancellationToken));
        var imported = await firstCatalog.SearchAsync("  МиРН  ", cancellationToken);
        Assert.Equal(2, imported.Count);
        Assert.NotEqual(imported[0].Region, imported[1].Region);

        using var restarted = new SqliteCityCatalog(path);
        Assert.Equal(0, await restarted.AddAsync(cities, cancellationToken));
        Assert.Equal(seededCities.Single(city => city.Name == "Казань"), Assert.Single(await restarted.SearchAsync("КАЗАН", cancellationToken)));
        Assert.Equal(imported, await restarted.SearchAsync("мирн", cancellationToken));
        Assert.Empty(await restarted.SearchAsync("%", cancellationToken));
    }

    public void Dispose() => _directory.Delete(recursive: true);
}
