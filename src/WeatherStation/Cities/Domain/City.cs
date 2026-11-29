namespace WeatherStation.Cities.Domain;

internal sealed record City(int Id, string Name, string Region, double Latitude, double Longitude)
{
    public string DisplayName => $"{Name}, {Region}";
}
