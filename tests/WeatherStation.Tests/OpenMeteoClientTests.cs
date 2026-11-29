using System.Net;
using System.Net.Http;
using System.Text;
using WeatherStation.Cities.Domain;
using WeatherStation.Weather.Infrastructure;
using Xunit;

namespace WeatherStation.Tests;

public sealed class OpenMeteoClientTests
{
    [Fact]
    public async Task GetsSevenLocalDaysAndKeepsMissingValues()
    {
        const string json = """
            {
              "timezone": "Asia/Vladivostok", "utc_offset_seconds": 36000,
              "current": { "time": "2026-11-29T02:15", "temperature_2m": -2, "relative_humidity_2m": null, "wind_speed_10m": 4.2, "weather_code": 3 },
              "daily": {
                "time": ["2026-11-29", "2026-11-30", "2026-12-01", "2026-12-02", "2026-12-03", "2026-12-04", "2026-12-05"],
                "temperature_2m_min": [-3, -2, -1, 1, 2, 3, 4],
                "temperature_2m_max": [1, 2, 3, 4, 5, 6, 7],
                "weather_code": [73, 0, 2, 3, 63, 95, 0],
                "precipitation_probability_max": [75, null, 5, 6, 80, 50, 0]
              }
            }
            """;
        using var httpClient = new HttpClient(new StubHttpHandler(request =>
        {
            var url = request.RequestUri!;
            Assert.Equal("/v1/forecast", url.AbsolutePath);
            Assert.Contains("latitude=43.1&longitude=131.9", url.Query);
            Assert.Contains("timezone=auto", url.Query);
            Assert.Contains("forecast_days=7", url.Query);
            Assert.Contains("temperature_unit=celsius&wind_speed_unit=ms", url.Query);
            Assert.Contains("precipitation_probability_max", url.Query);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        })) { BaseAddress = new Uri("https://api.open-meteo.com/") };

        var forecast = await new OpenMeteoClient(httpClient).LoadAsync(
            new City(1, "Владивосток", "Приморский край", 43.1, 131.9), TestContext.Current.CancellationToken);

        Assert.Equal(TimeSpan.FromHours(10), forecast.ObservedAt.Offset);
        Assert.Equal(-2, forecast.Temperature);
        Assert.Null(forecast.Humidity);
        Assert.Equal(4.2, forecast.WindSpeed);
        Assert.Equal(7, forecast.Days.Count);
        Assert.Equal(new DateOnly(2026, 11, 29), forecast.Days[0].Date);
        Assert.Equal("Снег", forecast.Days[0].Conditions);
        Assert.Equal(75, forecast.Days[0].PrecipitationProbability);
        Assert.Null(forecast.Days[1].PrecipitationProbability);
        Assert.Equal(new DateOnly(2026, 12, 5), forecast.Days[^1].Date);
    }
}
