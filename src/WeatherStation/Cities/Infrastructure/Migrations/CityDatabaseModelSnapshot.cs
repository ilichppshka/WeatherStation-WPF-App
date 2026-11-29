using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace WeatherStation.Cities.Infrastructure.Migrations;

[DbContext(typeof(CityDatabase))]
internal sealed class CityDatabaseModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasAnnotation("ProductVersion", "10.0.15");
        modelBuilder.Entity("WeatherStation.Cities.Infrastructure.CityRow", entity =>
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
    }
}
