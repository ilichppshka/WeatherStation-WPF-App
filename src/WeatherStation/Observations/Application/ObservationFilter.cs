using WeatherStation.Observations.Domain;

namespace WeatherStation.Observations.Application;

internal sealed record ObservationFilter(
    string Search = "",
    int? CityId = null,
    ObservationSource? Source = null,
    string? Tag = null,
    long? FromUtcTicks = null,
    long? UntilUtcTicks = null)
{
    public static ObservationFilter ForLocalDates(string search, int? cityId, ObservationSource? source, string? tag,
        DateTime? from, DateTime? through, TimeZoneInfo zone)
    {
        if (from?.Date > through?.Date)
        {
            throw new ObservationException("Начальная дата должна быть раньше конечной или совпадать с ней.");
        }

        return new ObservationFilter(search, cityId, source, tag,
            from is { } start ? StartOfDayUtcTicks(start.Date, zone) : null,
            through is { } end && end.Date < DateTime.MaxValue.Date ? StartOfDayUtcTicks(end.Date.AddDays(1), zone) : null);
    }

    private static long StartOfDayUtcTicks(DateTime local, TimeZoneInfo zone)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(local))
        {
            local = local.AddMinutes(1);
        }

        return zone.IsAmbiguousTime(local)
            ? new DateTimeOffset(local, zone.GetAmbiguousTimeOffsets(local).Max()).UtcTicks
            : TimeZoneInfo.ConvertTimeToUtc(local, zone).Ticks;
    }
}
