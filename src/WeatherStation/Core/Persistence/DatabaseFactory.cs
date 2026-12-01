using System.IO;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace WeatherStation.Core.Persistence;

internal sealed class DatabaseFactory : IDisposable
{
    private readonly string _path;
    private readonly DbContextOptions<WeatherStationDatabase> _options;
    private readonly SemaphoreSlim _initialization = new(1);
    private bool _initialized;

    public DatabaseFactory(string path)
    {
        _path = Path.GetFullPath(path);
        _options = CreateOptions(_path);
    }

    internal static DbContextOptions<WeatherStationDatabase> CreateOptions(string path) =>
        new DbContextOptionsBuilder<WeatherStationDatabase>()
            .UseSqlite(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false, ForeignKeys = true }.ToString())
            .Options;

    public async Task<WeatherStationDatabase> OpenAsync(CancellationToken cancellationToken)
    {
        await _initialization.WaitAsync(cancellationToken);
        try
        {
            if (!_initialized)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                await using var database = new WeatherStationDatabase(_options);
                await database.Database.MigrateAsync(cancellationToken);
                _initialized = true;
            }

            return new WeatherStationDatabase(_options);
        }
        finally
        {
            _initialization.Release();
        }
    }

    public void Dispose() => _initialization.Dispose();
}
