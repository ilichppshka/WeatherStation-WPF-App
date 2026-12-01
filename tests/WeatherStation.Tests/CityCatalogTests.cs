using System.IO;
using Microsoft.EntityFrameworkCore;
using WeatherStation.Cities.Application;
using WeatherStation.Cities.Infrastructure;
using WeatherStation.Core.Persistence;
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
        using var firstDatabase = new DatabaseFactory(path);
        var firstCatalog = new SqliteCityCatalog(firstDatabase);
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

        using var restartedDatabase = new DatabaseFactory(path);
        var restarted = new SqliteCityCatalog(restartedDatabase);
        Assert.Equal(0, await restarted.AddAsync(cities, cancellationToken));
        Assert.Equal(seededCities.Single(city => city.Name == "Казань"), Assert.Single(await restarted.SearchAsync("КАЗАН", cancellationToken)));
        Assert.Equal(imported, await restarted.SearchAsync("мирн", cancellationToken));
        Assert.Empty(await restarted.SearchAsync("%", cancellationToken));
    }

    [Fact]
    public async Task JournalMigrationPreservesTheExistingCityCatalog()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var path = Path.Combine(_directory.FullName, "previous.db");
        await using (var previous = new WeatherStationDatabase(DatabaseFactory.CreateOptions(path)))
        {
            await previous.Database.MigrateAsync("20261129000000_InitialCities", cancellationToken);
            await previous.Database.ExecuteSqlRawAsync("""
                INSERT INTO Cities (Id, Name, Region, Latitude, Longitude, NameKey, RegionKey)
                VALUES (42, 'Мирный', 'Республика Саха', 62.5, 113.9, 'МИРНЫЙ', 'РЕСПУБЛИКА САХА')
                """, cancellationToken);
        }

        using var factory = new DatabaseFactory(path);
        await using var updated = await factory.OpenAsync(cancellationToken);
        Assert.False(updated.Database.HasPendingModelChanges());
        Assert.Empty(await updated.Observations.ToListAsync(cancellationToken));
        Assert.Empty(await updated.Tags.ToListAsync(cancellationToken));
        var cities = await new SqliteCityCatalog(factory).SearchAsync("", cancellationToken);
        Assert.Equal(6, cities.Count);
        Assert.Equal(42, Assert.Single(cities, city => city.Name == "Мирный").Id);
        Assert.Equal(3, Assert.Single(cities, city => city.Name == "Казань").Id);
    }

    public void Dispose() => _directory.Delete(recursive: true);
}
