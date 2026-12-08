namespace WeatherStation.Observations.Domain;

internal enum ObservationSource
{
    Manual = 1,
    OpenMeteo = 2,
}

internal readonly record struct WeatherMeasurements(double? Temperature, double? Humidity, double? WindSpeed)
{
    public bool HasValue => Temperature.HasValue || Humidity.HasValue || WindSpeed.HasValue;

    public double? GetValue(ObservationMetric metric) => metric switch
    {
        ObservationMetric.Temperature => Temperature,
        ObservationMetric.Humidity => Humidity,
        ObservationMetric.WindSpeed => WindSpeed,
        _ => throw new ArgumentOutOfRangeException(nameof(metric)),
    };
}

internal sealed record ObservationDraft(
    int CityId,
    DateTimeOffset ObservedAt,
    WeatherMeasurements Measurements,
    string Note,
    IReadOnlyList<string> Tags);

internal sealed record Observation(Guid Id, ObservationSource Source, ObservationDraft Data)
{
    public DateTimeOffset? AddedAt { get; init; }
}
