using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using WeatherStation.Cities.Domain;
using WeatherStation.Weather.Application;

namespace WeatherStation.Weather.Infrastructure;

internal sealed class OpenMeteoClient(HttpClient httpClient) : IWeatherClient
{
    public async Task<WeatherForecast> LoadAsync(City city, CancellationToken cancellationToken)
    {
        var location = FormattableString.Invariant($"latitude={city.Latitude}&longitude={city.Longitude}");
        var url = $"https://api.open-meteo.com/v1/forecast?{location}&forecast_days=7&timezone=auto&temperature_unit=celsius&wind_speed_unit=ms"
            + "&current=temperature_2m,relative_humidity_2m,wind_speed_10m,weather_code"
            + "&daily=temperature_2m_min,temperature_2m_max,weather_code,precipitation_probability_max";

        try
        {
            using var response = await httpClient.GetAsync(url, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var data = await response.Content.ReadFromJsonAsync<Response>(cancellationToken).ConfigureAwait(false);
            return ConvertForecast(data);
        }
        catch (HttpRequestException exception)
        {
            throw new WeatherLoadException($"Не удалось получить данные Open-Meteo. {exception.Message}", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new WeatherLoadException("Open-Meteo не ответил вовремя.", exception);
        }
        catch (JsonException exception)
        {
            throw new WeatherLoadException("Open-Meteo вернул данные в неизвестном формате.", exception);
        }
    }

    private static WeatherForecast ConvertForecast(Response? response)
    {
        if (response?.Current is not { Time: { } time } current || response.Daily is not { Dates.Length: 7 } daily
            || string.IsNullOrWhiteSpace(response.Timezone) || response.UtcOffsetSeconds is < -50400 or > 50400
            || response.UtcOffsetSeconds % 60 != 0)
        {
            throw new WeatherLoadException("В ответе Open-Meteo нет времени наблюдения или прогноза на семь дней.");
        }

        var observedAt = new DateTimeOffset(DateTime.SpecifyKind(time, DateTimeKind.Unspecified),
            TimeSpan.FromSeconds(response.UtcOffsetSeconds));
        var days = new ForecastDay[daily.Dates.Length];

        for (var index = 0; index < days.Length; index++)
        {
            days[index] = new ForecastDay(daily.Dates[index], ValueAt(daily.Minimum, index), ValueAt(daily.Maximum, index),
                DescribeConditions(ValueAt(daily.WeatherCodes, index)), ValueAt(daily.PrecipitationProbability, index));
        }

        return new WeatherForecast(observedAt, response.Timezone, current.Temperature, current.Humidity,
            current.WindSpeed, DescribeConditions(current.WeatherCode), days);
    }

    private static T? ValueAt<T>(T?[]? values, int index) where T : struct =>
        values is not null && index < values.Length ? values[index] : null;

    private static string DescribeConditions(int? code) => code switch
    {
        0 => "Ясно",
        1 => "Преимущественно ясно",
        2 => "Переменная облачность",
        3 => "Пасмурно",
        45 or 48 => "Туман",
        51 or 53 or 55 => "Морось",
        56 or 57 => "Ледяная морось",
        61 or 63 or 65 => "Дождь",
        66 or 67 => "Ледяной дождь",
        71 or 73 or 75 or 77 => "Снег",
        80 or 81 or 82 => "Ливень",
        85 or 86 => "Снегопад",
        95 => "Гроза",
        96 or 99 => "Гроза с градом",
        _ => "Нет данных"
    };

    private sealed record Response(Current? Current, Daily? Daily, string? Timezone,
        [property: JsonPropertyName("utc_offset_seconds")] int UtcOffsetSeconds);

    private sealed record Current(DateTime? Time,
        [property: JsonPropertyName("temperature_2m")] double? Temperature,
        [property: JsonPropertyName("relative_humidity_2m")] double? Humidity,
        [property: JsonPropertyName("wind_speed_10m")] double? WindSpeed,
        [property: JsonPropertyName("weather_code")] int? WeatherCode);

    private sealed record Daily(
        [property: JsonPropertyName("time")] DateOnly[] Dates,
        [property: JsonPropertyName("temperature_2m_min")] double?[]? Minimum,
        [property: JsonPropertyName("temperature_2m_max")] double?[]? Maximum,
        [property: JsonPropertyName("weather_code")] int?[]? WeatherCodes,
        [property: JsonPropertyName("precipitation_probability_max")] int?[]? PrecipitationProbability);
}
