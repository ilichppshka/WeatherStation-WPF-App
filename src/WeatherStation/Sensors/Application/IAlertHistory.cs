using WeatherStation.Observations.Domain;
using WeatherStation.Sensors.Domain;

namespace WeatherStation.Sensors.Application;

internal interface IAlertHistory
{
    Task<IReadOnlyList<AlertEntry>> ListAlertsAsync(CancellationToken cancellationToken = default);
}

internal sealed record AlertEntry(Guid ObservationId, ObservationMetric Metric, string CityName, string Region,
    DateTimeOffset TriggeredAt, double Measurement, SensorThreshold Threshold)
{
    public string CityLabel => $"{CityName}, {Region}";
}
