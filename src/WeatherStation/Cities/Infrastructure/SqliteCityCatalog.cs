using System.IO;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WeatherStation.Cities.Application;
using WeatherStation.Cities.Domain;
using WeatherStation.Core;
using WeatherStation.Core.Persistence;

namespace WeatherStation.Cities.Infrastructure;

internal sealed class SqliteCityCatalog(DatabaseFactory databases) : ICityCatalog
{
    public Task<IReadOnlyList<City>> SearchAsync(string query, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<City>>(async () =>
        {
            await using var database = await databases.OpenAsync(cancellationToken);
            var key = SearchKey.Normalize(query);
            var cities = await database.Cities.AsNoTracking()
                .Where(city => city.NameKey.Contains(key))
                .Select(city => new City(city.Id, city.Name, city.Region, city.Latitude, city.Longitude))
                .ToListAsync(cancellationToken);

            return [.. cities.OrderBy(city => city.Name, StringComparer.Create(new("ru-RU"), ignoreCase: true))
                .ThenBy(city => city.Region)];
        }, cancellationToken);

    public Task<int> AddAsync(IReadOnlyList<CityCandidate> cities, CancellationToken cancellationToken) =>
        RunAsync(async () =>
        {
            await using var database = await databases.OpenAsync(cancellationToken);
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            var added = 0;
            foreach (var city in cities)
            {
                added += await InsertIfMissingAsync(database, city, cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return added;
        }, cancellationToken);

    internal static Task<int> InsertIfMissingAsync(WeatherStationDatabase database, CityCandidate city, CancellationToken cancellationToken)
    {
        var name = city.Name.Trim();
        var region = city.Region.Trim();
        return database.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Cities (Name, Region, Latitude, Longitude, NameKey, RegionKey)
            VALUES ({name}, {region}, {city.Latitude}, {city.Longitude}, {SearchKey.Normalize(name)}, {SearchKey.Normalize(region)})
            ON CONFLICT(NameKey, RegionKey) DO NOTHING
            """, cancellationToken);
    }

    private static Task<T> RunAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken) =>
        Task.Run(async () =>
        {
            try
            {
                return await operation();
            }
            catch (Exception exception) when (exception is SqliteException or IOException or UnauthorizedAccessException)
            {
                throw new CityCatalogException($"Не удалось открыть или обновить справочник городов. {exception.Message}", exception);
            }
        }, cancellationToken);
}
