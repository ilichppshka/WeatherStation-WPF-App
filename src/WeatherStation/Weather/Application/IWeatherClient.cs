using WeatherStation.Cities.Domain;

namespace WeatherStation.Weather.Application;

internal interface IWeatherClient
{
    Task<WeatherForecast> LoadAsync(City city, CancellationToken cancellationToken);
}

internal sealed record WeatherForecast(
    DateTimeOffset ObservedAt,
    string TimeZone,
    double? Temperature,
    double? Humidity,
    double? WindSpeed,
    string Conditions,
    IReadOnlyList<ForecastDay> Days);

internal sealed record ForecastDay(DateOnly Date, double? Minimum, double? Maximum, string Conditions, int? PrecipitationProbability);

internal sealed class WeatherLoadException(string message, Exception? innerException = null) : Exception(message, innerException);
