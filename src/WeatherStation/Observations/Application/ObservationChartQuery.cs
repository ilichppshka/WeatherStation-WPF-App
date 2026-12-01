using WeatherStation.Observations.Domain;

namespace WeatherStation.Observations.Application;

internal sealed class ObservationChartQuery(IObservationStore store, TimeProvider clock)
{
    public async Task<ObservationChartData> LoadAsync(int cityId, int days, ObservationMetric metric,
        CancellationToken cancellationToken = default)
    {
        var zone = clock.LocalTimeZone;
        var today = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).Date;
        var filter = ObservationFilter.ForLocalDates("", cityId, null, null, today.AddDays(1 - days), today, zone);
        var entries = await store.ListAsync(filter, cancellationToken);
        var points = new List<ObservationChartPoint>();
        foreach (var entry in entries.OrderBy(item => item.Observation.Data.ObservedAt))
        {
            var data = entry.Observation.Data;
            if (GetValue(data.Measurements, metric) is { } value)
            {
                points.Add(new(data.ObservedAt, value));
            }
        }

        return new(filter.FromUtcTicks.GetValueOrDefault(), filter.UntilUtcTicks ?? DateTime.MaxValue.Ticks, zone, points);
    }

    private static double? GetValue(WeatherMeasurements measurements, ObservationMetric metric) => metric switch
    {
        ObservationMetric.Temperature => measurements.Temperature,
        ObservationMetric.Humidity => measurements.Humidity,
        ObservationMetric.WindSpeed => measurements.WindSpeed,
        _ => throw new ArgumentOutOfRangeException(nameof(metric)),
    };
}

internal enum ObservationMetric
{
    Temperature,
    Humidity,
    WindSpeed,
}

internal sealed record ObservationChartData(
    long FromUtcTicks, long UntilUtcTicks, TimeZoneInfo TimeZone, IReadOnlyList<ObservationChartPoint> Points);

internal readonly record struct ObservationChartPoint(DateTimeOffset ObservedAt, double Value);
