namespace WeatherStation.Cities.Application;

internal interface ICityImportSource
{
    IReadOnlyList<CityImportPage> Pages { get; }
    Task<CitySourceResult> LoadAsync(CityImportPage page, CancellationToken cancellationToken);
}

internal sealed record CityImportPage(string Region, string Article);

internal sealed record CitySourceResult(IReadOnlyList<CityCandidate> Cities, IReadOnlyList<string> Skipped);

internal sealed class CityImportSourceException(string message, Exception? innerException = null) : Exception(message, innerException);
