using Microsoft.EntityFrameworkCore;

namespace WeatherStation.Cities.Infrastructure;

internal sealed class CityDatabase(DbContextOptions<CityDatabase> options) : DbContext(options)
{
    public DbSet<CityRow> Cities => Set<CityRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CityRow>(entity =>
        {
            entity.ToTable("Cities");
            entity.HasIndex(city => new { city.NameKey, city.RegionKey }).IsUnique();
        });
    }
}

internal sealed class CityRow
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Region { get; set; } = "";
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string NameKey { get; set; } = "";
    public string RegionKey { get; set; } = "";
}
