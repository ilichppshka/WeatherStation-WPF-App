using System.Globalization;
using WeatherStation.Observations.Application;
using WeatherStation.Observations.Domain;

namespace WeatherStation.Observations.Presentation;

internal sealed class JournalRow(JournalEntry entry)
{
    internal static CultureInfo Culture { get; } = CultureInfo.GetCultureInfo("ru-RU");

    public Observation Observation => entry.Observation;
    public string City => $"{entry.CityName}, {entry.Region}";
    public JournalCityGroup CityGroup => new(Observation.Data.CityId, City);
    public long ObservedAtUtcTicks => Observation.Data.ObservedAt.UtcTicks;
    public string LocalTime => Observation.Data.ObservedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm", Culture);
    public string OriginalTime => Observation.Data.ObservedAt.ToString("dd.MM.yyyy HH:mm:ss 'UTC'zzz", Culture);
    public bool IsManual => Observation.Source == ObservationSource.Manual;
    public string AddedAt => Observation.AddedAt?.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss 'UTC'zzz", Culture) ?? "Неизвестно";
    public string Source => Observation.Source == ObservationSource.OpenMeteo ? "Open-Meteo" : "Ручной замер";
    public string Temperature => FormatValue(Observation.Data.Measurements.Temperature, "°C");
    public string Humidity => FormatValue(Observation.Data.Measurements.Humidity, "%");
    public string WindSpeed => FormatValue(Observation.Data.Measurements.WindSpeed, "м/с");
    public string Note => Observation.Data.Note.Length > 0 ? Observation.Data.Note : "—";
    public string Tags => Observation.Data.Tags.Count > 0 ? string.Join(", ", Observation.Data.Tags) : "—";

    internal static string FormatValue(double? value, string unit) =>
        value is { } number ? $"{number.ToString("G", Culture)} {unit}" : "Нет данных";
}

internal sealed record JournalCityGroup(int Id, string Label);
