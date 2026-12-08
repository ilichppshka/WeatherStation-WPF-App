using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace WeatherStation.Core.Persistence.Migrations;

[DbContext(typeof(WeatherStationDatabase))]
internal sealed class WeatherStationDatabaseModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasAnnotation("ProductVersion", "10.0.15");
        const string city = "WeatherStation.Core.Persistence.CityRow";
        const string observation = "WeatherStation.Core.Persistence.ObservationRow";
        const string tag = "WeatherStation.Core.Persistence.TagRow";
        const string observationTag = "WeatherStation.Core.Persistence.ObservationTagRow";
        const string sensor = "WeatherStation.Core.Persistence.SensorRow";
        const string alert = "WeatherStation.Core.Persistence.AlertRow";

        modelBuilder.Entity(city, entity =>
        {
            entity.Property<int>("Id").ValueGeneratedOnAdd().HasColumnType("INTEGER");
            entity.Property<double>("Latitude").HasColumnType("REAL");
            entity.Property<double>("Longitude").HasColumnType("REAL");
            entity.Property<string>("Name").IsRequired().HasColumnType("TEXT");
            entity.Property<string>("NameKey").IsRequired().HasColumnType("TEXT");
            entity.Property<string>("Region").IsRequired().HasColumnType("TEXT");
            entity.Property<string>("RegionKey").IsRequired().HasColumnType("TEXT");
            entity.HasKey("Id");
            entity.HasIndex("NameKey", "RegionKey").IsUnique();
            entity.ToTable("Cities");
        });
        modelBuilder.Entity(observation, entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("TEXT");
            entity.Property<long?>("AddedAtUtcTicks").HasColumnType("INTEGER");
            entity.Property<int>("CityId").HasColumnType("INTEGER");
            entity.Property<double?>("Humidity").HasColumnType("REAL");
            entity.Property<string>("Note").IsRequired().HasColumnType("TEXT");
            entity.Property<string>("NoteKey").IsRequired().HasColumnType("TEXT");
            entity.Property<long>("ObservedAtUtcTicks").HasColumnType("INTEGER");
            entity.Property<int>("OffsetMinutes").HasColumnType("INTEGER");
            entity.Property<int>("Source").HasColumnType("INTEGER");
            entity.Property<double?>("Temperature").HasColumnType("REAL");
            entity.Property<double?>("WindSpeed").HasColumnType("REAL");
            entity.HasKey("Id");
            entity.HasIndex("CityId", "ObservedAtUtcTicks");
            entity.ToTable("Observations");
        });
        modelBuilder.Entity(tag, entity =>
        {
            entity.Property<int>("Id").ValueGeneratedOnAdd().HasColumnType("INTEGER");
            entity.Property<string>("Name").IsRequired().HasColumnType("TEXT");
            entity.Property<string>("NameKey").IsRequired().HasColumnType("TEXT");
            entity.HasKey("Id");
            entity.HasIndex("NameKey").IsUnique();
            entity.ToTable("Tags");
        });
        modelBuilder.Entity(observationTag, entity =>
        {
            entity.Property<Guid>("ObservationId").HasColumnType("TEXT");
            entity.Property<int>("TagId").HasColumnType("INTEGER");
            entity.HasKey("ObservationId", "TagId");
            entity.HasIndex("TagId");
            entity.ToTable("ObservationTags");
        });
        modelBuilder.Entity(observation, entity =>
            entity.HasOne(city, "City").WithMany().HasForeignKey("CityId").OnDelete(DeleteBehavior.Restrict).IsRequired());
        modelBuilder.Entity(observationTag, entity =>
        {
            entity.HasOne(observation, null).WithMany("TagLinks").HasForeignKey("ObservationId").OnDelete(DeleteBehavior.Cascade).IsRequired();
            entity.HasOne(tag, "Tag").WithMany().HasForeignKey("TagId").OnDelete(DeleteBehavior.Cascade).IsRequired();
        });
        modelBuilder.Entity(sensor, entity =>
        {
            entity.Property<int>("CityId").HasColumnType("INTEGER");
            entity.Property<int>("Metric").HasColumnType("INTEGER");
            entity.Property<int?>("Direction").HasColumnType("INTEGER");
            entity.Property<double?>("ThresholdValue").HasColumnType("REAL");
            entity.HasKey("CityId", "Metric");
            entity.ToTable("Sensors");
            entity.HasOne(city, "City").WithMany().HasForeignKey("CityId").OnDelete(DeleteBehavior.Restrict).IsRequired();
        });
        modelBuilder.Entity(alert, entity =>
        {
            entity.Property<Guid>("ObservationId").HasColumnType("TEXT");
            entity.Property<int>("Metric").HasColumnType("INTEGER");
            entity.Property<int>("CityId").HasColumnType("INTEGER");
            entity.Property<int>("Direction").HasColumnType("INTEGER");
            entity.Property<double>("Measurement").HasColumnType("REAL");
            entity.Property<double>("ThresholdValue").HasColumnType("REAL");
            entity.Property<long>("TriggeredAtUtcTicks").HasColumnType("INTEGER");
            entity.HasKey("ObservationId", "Metric");
            entity.HasIndex("CityId");
            entity.HasIndex("TriggeredAtUtcTicks");
            entity.ToTable("Alerts");
            entity.HasOne(observation, null).WithMany().HasForeignKey("ObservationId").OnDelete(DeleteBehavior.Cascade).IsRequired();
            entity.HasOne(city, "City").WithMany().HasForeignKey("CityId").OnDelete(DeleteBehavior.Restrict).IsRequired();
        });
    }
}
