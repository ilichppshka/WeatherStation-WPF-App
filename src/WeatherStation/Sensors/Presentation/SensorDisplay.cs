using System.Globalization;
using WeatherStation.Observations.Domain;
using WeatherStation.Sensors.Domain;

namespace WeatherStation.Sensors.Presentation;

internal sealed record SensorMetricOption(ObservationMetric Value, string Label, string Unit)
{
    public static IReadOnlyList<SensorMetricOption> Options { get; } =
    [
        new(ObservationMetric.Temperature, "Температура", "°C"),
        new(ObservationMetric.Humidity, "Влажность", "%"),
        new(ObservationMetric.WindSpeed, "Скорость ветра", "м/с"),
    ];

    public static SensorMetricOption For(ObservationMetric metric) => Options.Single(option => option.Value == metric);

    public string Format(double value) => $"{value.ToString("G", SensorConditionOption.Culture)} {Unit}";
}

internal sealed record SensorConditionOption(ThresholdDirection? Value, string Label)
{
    internal static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("ru-RU");

    public static IReadOnlyList<SensorConditionOption> Options { get; } =
    [
        new(null, "Без порога"),
        new(ThresholdDirection.AtMost, "Не выше"),
        new(ThresholdDirection.AtLeast, "Не ниже"),
    ];

    public static SensorConditionOption For(ThresholdDirection? direction) => Options.Single(option => option.Value == direction);

    public static string Describe(SensorThreshold threshold, SensorMetricOption metric) =>
        $"{For(threshold.Direction).Label} {metric.Format(threshold.Value)}";
}
