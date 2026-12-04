using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using WeatherStation.Observations.Application;
using WeatherStation.Observations.Domain;

namespace WeatherStation.Observations.Infrastructure;

internal static class JournalJson
{
    private const int Version = 1;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static async Task<JArray> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var buffer = new StreamReader(stream, Utf8, leaveOpen: true);
        try
        {
            var json = await buffer.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            // Json.NET accepts nonstandard syntax such as trailing commas and comments.
            System.Text.Json.JsonDocument.Parse(json).Dispose();
            using var text = new StringReader(json);
            using var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None };
            var root = await JObject.LoadAsync(reader, new JsonLoadSettings
            {
                DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error,
            }, cancellationToken).ConfigureAwait(false);

            if (root["version"] is not JValue { Type: JTokenType.Integer } version ||
                !string.Equals(version.ToString(CultureInfo.InvariantCulture), Version.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
            {
                throw new JournalFileException("Версия формата этого файла не поддерживается.");
            }

            return root["observations"] as JArray
                ?? throw new JournalFileException("В файле отсутствует массив наблюдений.");
        }
        catch (Exception exception) when (exception is JsonException or System.Text.Json.JsonException or DecoderFallbackException)
        {
            throw new JournalFileException($"Не удалось прочитать JSON журнала. {exception.Message}", exception);
        }
    }

    public static Guid ReadId(JToken token)
    {
        var entry = RequireObject(token, "Запись наблюдения");
        if (!Guid.TryParseExact(ReadText(entry, "id"), "D", out var id) || id == Guid.Empty)
        {
            throw new JournalFileException("Укажите идентификатор наблюдения в формате GUID.");
        }

        return id;
    }

    public static JournalTransferEntry ReadEntry(JToken token) => ReadEntry(token, ReadId(token));

    public static JournalTransferEntry ReadEntry(JToken token, Guid id)
    {
        var entry = RequireObject(token, "Запись наблюдения");
        var city = RequireObject(entry["city"], "Город");
        var name = ReadText(city, "name").Trim();
        var region = ReadText(city, "region").Trim();
        var latitude = ReadNumber(city, "latitude");
        var longitude = ReadNumber(city, "longitude");
        if (name.Length == 0 || region.Length == 0 || latitude is not (>= -90 and <= 90) || longitude is not (>= -180 and <= 180))
        {
            throw new JournalFileException("Укажите название, регион и допустимые координаты города.");
        }

        var source = ReadText(entry, "source") switch
        {
            "manual" => ObservationSource.Manual,
            "open-meteo" => ObservationSource.OpenMeteo,
            _ => throw new JournalFileException("Неизвестный источник наблюдения."),
        };
        var measurements = RequireObject(entry["measurements"], "Погодные показатели");
        return new JournalTransferEntry(id, new(name, region, latitude.Value, longitude.Value), ReadTime(entry),
            source, new(ReadNumber(measurements, "temperature"), ReadNumber(measurements, "humidity"), ReadNumber(measurements, "windSpeed")),
            ReadText(entry, "note", optional: true), ReadTags(entry));
    }

    public static async Task WriteAsync(Stream stream, IReadOnlyList<JournalTransferEntry> entries, CancellationToken cancellationToken)
    {
        await using var buffer = new StreamWriter(stream, Utf8, leaveOpen: true);
        using var writer = new JsonTextWriter(buffer) { Formatting = Formatting.Indented };
        await writer.WriteStartObjectAsync(cancellationToken).ConfigureAwait(false);
        await writer.WritePropertyNameAsync("version", cancellationToken).ConfigureAwait(false);
        await writer.WriteValueAsync(Version, cancellationToken).ConfigureAwait(false);
        await writer.WritePropertyNameAsync("observations", cancellationToken).ConfigureAwait(false);
        await writer.WriteStartArrayAsync(cancellationToken).ConfigureAwait(false);
        foreach (var entry in entries)
        {
            await WriteEntry(entry).WriteToAsync(writer, cancellationToken).ConfigureAwait(false);
        }

        await writer.WriteEndArrayAsync(cancellationToken).ConfigureAwait(false);
        await writer.WriteEndObjectAsync(cancellationToken).ConfigureAwait(false);
        await buffer.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static JObject WriteEntry(JournalTransferEntry entry) => new()
    {
        ["id"] = entry.Id.ToString("D"),
        ["city"] = new JObject
        {
            ["name"] = entry.City.Name,
            ["region"] = entry.City.Region,
            ["latitude"] = entry.City.Latitude,
            ["longitude"] = entry.City.Longitude,
        },
        ["observedAt"] = entry.ObservedAt.ToString("O", CultureInfo.InvariantCulture),
        ["source"] = entry.Source switch
        {
            ObservationSource.Manual => "manual",
            ObservationSource.OpenMeteo => "open-meteo",
            _ => throw new JournalFileException("Неизвестный источник наблюдения."),
        },
        ["measurements"] = new JObject
        {
            ["temperature"] = new JValue(entry.Measurements.Temperature),
            ["humidity"] = new JValue(entry.Measurements.Humidity),
            ["windSpeed"] = new JValue(entry.Measurements.WindSpeed),
        },
        ["note"] = entry.Note,
        ["tags"] = new JArray(entry.Tags),
    };

    private static JObject RequireObject(JToken? value, string label) =>
        value as JObject ?? throw new JournalFileException($"{label}: ожидается объект JSON.");

    private static string ReadText(JObject obj, string name, bool optional = false) => obj[name] switch
    {
        JValue { Type: JTokenType.String, Value: string text } => text,
        null or { Type: JTokenType.Null } when optional => "",
        _ => throw new JournalFileException($"Поле «{name}» должно быть строкой."),
    };

    private static double? ReadNumber(JObject obj, string name) => obj[name] switch
    {
        null or { Type: JTokenType.Null } => null,
        JValue { Type: JTokenType.Float or JTokenType.Integer } value
            when double.TryParse(value.ToString(CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                && double.IsFinite(number) => number,
        _ => throw new JournalFileException($"Поле «{name}» должно содержать конечное число."),
    };

    private static DateTimeOffset ReadTime(JObject entry)
    {
        var text = ReadText(entry, "observedAt");
        if (text.EndsWith('Z'))
        {
            text = text[..^1] + "+00:00";
        }

        return DateTimeOffset.TryParseExact(text, "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time : throw new JournalFileException("Укажите дату наблюдения со смещением UTC.");
    }

    private static IReadOnlyList<string> ReadTags(JObject entry) => entry["tags"] switch
    {
        null or { Type: JTokenType.Null } => [],
        JArray tags => [.. tags.Select(tag => tag is JValue { Type: JTokenType.String, Value: string name }
            ? name : throw new JournalFileException("Каждый тег должен быть строкой."))],
        _ => throw new JournalFileException("Поле «tags» должно содержать массив тегов."),
    };
}
