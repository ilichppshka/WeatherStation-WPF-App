namespace WeatherStation.Core;

internal static class SearchKey
{
    public static string Normalize(string value) => value.Trim().Normalize().ToUpperInvariant();
}
