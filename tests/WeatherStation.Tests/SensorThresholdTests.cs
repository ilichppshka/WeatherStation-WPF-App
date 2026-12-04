using WeatherStation.Observations.Domain;
using WeatherStation.Sensors.Domain;
using Xunit;

namespace WeatherStation.Tests;

public sealed class SensorThresholdTests
{
    [Theory]
    [InlineData(-2d, true, false)]
    [InlineData(0d, true, true)]
    [InlineData(2d, false, true)]
    [InlineData(null, false, false)]
    public void BothDirectionsIncludeEqualityAndSkipMissingValues(double? value, bool atMost, bool atLeast)
    {
        Assert.Equal(atMost, new SensorThreshold(ThresholdDirection.AtMost, 0).Matches(value));
        Assert.Equal(atLeast, new SensorThreshold(ThresholdDirection.AtLeast, 0).Matches(value));
    }

    [Fact]
    public void ThresholdRespectsMetricRange()
    {
        var threshold = new SensorThreshold(ThresholdDirection.AtMost, -1);
        Assert.Null(threshold.GetValidationError(ObservationMetric.Temperature));
        Assert.NotNull(threshold.GetValidationError(ObservationMetric.Humidity));
        Assert.NotNull(threshold.GetValidationError(ObservationMetric.WindSpeed));
        Assert.Null((threshold with { Value = 100 }).GetValidationError(ObservationMetric.Humidity));
        Assert.NotNull((threshold with { Value = 101 }).GetValidationError(ObservationMetric.Humidity));
        Assert.NotNull((threshold with { Value = double.PositiveInfinity }).GetValidationError(ObservationMetric.Temperature));
        Assert.NotNull((threshold with { Direction = default }).GetValidationError(ObservationMetric.Temperature));
    }
}
