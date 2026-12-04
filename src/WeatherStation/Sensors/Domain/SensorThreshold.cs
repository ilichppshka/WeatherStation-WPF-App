using WeatherStation.Observations.Domain;

namespace WeatherStation.Sensors.Domain;

internal enum ThresholdDirection
{
    AtMost = 1,
    AtLeast = 2,
}

internal readonly record struct SensorThreshold(ThresholdDirection Direction, double Value)
{
    public string? GetValidationError(ObservationMetric metric)
    {
        if (Direction is not (ThresholdDirection.AtMost or ThresholdDirection.AtLeast))
        {
            return "Выберите условие порога.";
        }

        if (!double.IsFinite(Value))
        {
            return "Введите конечное число для порога.";
        }

        return metric switch
        {
            ObservationMetric.Temperature => null,
            ObservationMetric.Humidity => Value is < 0 or > 100 ? "Порог влажности должен быть от 0 до 100 %." : null,
            ObservationMetric.WindSpeed => Value < 0 ? "Порог скорости ветра должен быть неотрицательным." : null,
            _ => "Выберите погодный показатель.",
        };
    }

    public bool Matches(double? measurement) => Direction switch
    {
        ThresholdDirection.AtMost => measurement <= Value,
        ThresholdDirection.AtLeast => measurement >= Value,
        _ => false,
    };
}
