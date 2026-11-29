using WeatherStation.Cities.Domain;

namespace WeatherStation.Cities.Application;

internal interface ICityCatalog
{
    Task<IReadOnlyList<City>> SearchAsync(string query, CancellationToken cancellationToken = default);
    Task<int> AddAsync(IReadOnlyList<CityCandidate> cities, CancellationToken cancellationToken);
}

internal sealed record CityCandidate(string Name, string Region, double Latitude, double Longitude);

internal sealed class CityCatalogException(string message, Exception innerException) : Exception(message, innerException);
