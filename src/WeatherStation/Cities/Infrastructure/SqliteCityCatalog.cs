using System.IO;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WeatherStation.Cities.Application;
using WeatherStation.Cities.Domain;

namespace WeatherStation.Cities.Infrastructure;

internal sealed class SqliteCityCatalog : ICityCatalog, IDisposable
{
    private readonly string _path;
    private readonly DbContextOptions<CityDatabase> _options;
    private readonly SemaphoreSlim _initialization = new(1);
    private bool _initialized;

    public SqliteCityCatalog(string path)
    {
        _path = Path.GetFullPath(path);
        _options = new DbContextOptionsBuilder<CityDatabase>()
            .UseSqlite(new SqliteConnectionStringBuilder { DataSource = _path, Pooling = false }.ToString())
            .Options;
    }

    public Task<IReadOnlyList<City>> SearchAsync(string query, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<City>>(async () =>
        {
            await using var database = await OpenAsync(cancellationToken);
            var key = Normalize(query);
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
            await using var database = await OpenAsync(cancellationToken);
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            var added = 0;
            foreach (var city in cities)
            {
                var name = city.Name.Trim();
                var region = city.Region.Trim();
                added += await database.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO Cities (Name, Region, Latitude, Longitude, NameKey, RegionKey)
                    VALUES ({name}, {region}, {city.Latitude}, {city.Longitude}, {Normalize(name)}, {Normalize(region)})
                    ON CONFLICT(NameKey, RegionKey) DO NOTHING
                    """, cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return added;
        }, cancellationToken);

    public void Dispose() => _initialization.Dispose();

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

    private async Task<CityDatabase> OpenAsync(CancellationToken cancellationToken)
    {
        await _initialization.WaitAsync(cancellationToken);
        try
        {
            if (!_initialized)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                await using var database = new CityDatabase(_options);
                await database.Database.MigrateAsync(cancellationToken);
                _initialized = true;
            }

            return new CityDatabase(_options);
        }
        finally
        {
            _initialization.Release();
        }
    }

    private static string Normalize(string value) => value.Trim().Normalize().ToUpperInvariant();
}
