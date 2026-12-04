using WeatherStation.Observations.Domain;
using WeatherStation.Sensors.Domain;

namespace WeatherStation.Sensors.Application;

internal interface ISensorStore
{
    Task<IReadOnlyList<SensorEntry>> ListSensorsAsync(CancellationToken cancellationToken = default);
    Task<bool> TryAddAsync(SensorKey key, SensorThreshold? threshold, CancellationToken cancellationToken = default);
    Task UpdateAsync(SensorKey key, SensorThreshold? threshold, CancellationToken cancellationToken = default);
    Task DeleteAsync(SensorKey key, CancellationToken cancellationToken = default);
}

internal readonly record struct SensorKey(int CityId, ObservationMetric Metric);

internal sealed record SensorEntry(SensorKey Key, string CityName, string Region, SensorThreshold? Threshold)
{
    public string CityLabel => $"{CityName}, {Region}";
}

internal sealed class SensorException(string message, Exception? innerException = null) : Exception(message, innerException);
