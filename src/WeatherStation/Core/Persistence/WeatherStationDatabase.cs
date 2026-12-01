using Microsoft.EntityFrameworkCore;

namespace WeatherStation.Core.Persistence;

internal sealed class WeatherStationDatabase(DbContextOptions<WeatherStationDatabase> options) : DbContext(options)
{
    public DbSet<CityRow> Cities => Set<CityRow>();
    public DbSet<ObservationRow> Observations => Set<ObservationRow>();
    public DbSet<TagRow> Tags => Set<TagRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CityRow>(entity =>
        {
            entity.ToTable("Cities");
            entity.HasIndex(city => new { city.NameKey, city.RegionKey }).IsUnique();
        });
        modelBuilder.Entity<ObservationRow>(entity =>
        {
            entity.HasIndex(row => new { row.CityId, row.ObservedAtUtcTicks });
            entity.HasOne(row => row.City).WithMany().HasForeignKey(row => row.CityId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<TagRow>().HasIndex(row => row.NameKey).IsUnique();
        modelBuilder.Entity<ObservationTagRow>(entity =>
        {
            entity.ToTable("ObservationTags");
            entity.HasKey(row => new { row.ObservationId, row.TagId });
            entity.HasOne<ObservationRow>().WithMany(row => row.TagLinks).HasForeignKey(row => row.ObservationId);
            entity.HasOne(row => row.Tag).WithMany().HasForeignKey(row => row.TagId);
        });
    }
}

internal sealed class ObservationRow
{
    public Guid Id { get; set; }
    public int CityId { get; set; }
    public CityRow City { get; set; } = null!;
    public long ObservedAtUtcTicks { get; set; }
    public int OffsetMinutes { get; set; }
    public int Source { get; set; }
    public double? Temperature { get; set; }
    public double? Humidity { get; set; }
    public double? WindSpeed { get; set; }
    public string Note { get; set; } = "";
    public string NoteKey { get; set; } = "";
    public List<ObservationTagRow> TagLinks { get; set; } = [];
}

internal sealed class TagRow
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string NameKey { get; set; } = "";
}

internal sealed class ObservationTagRow
{
    public Guid ObservationId { get; set; }
    public int TagId { get; set; }
    public TagRow Tag { get; set; } = null!;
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
