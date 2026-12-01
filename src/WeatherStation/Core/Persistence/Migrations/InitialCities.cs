using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace WeatherStation.Core.Persistence.Migrations;

[DbContext(typeof(WeatherStationDatabase))]
[Migration("20261129000000_InitialCities")]
internal sealed class InitialCities : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Cities",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false).Annotation("Sqlite:Autoincrement", true),
                Name = table.Column<string>(type: "TEXT", nullable: false),
                Region = table.Column<string>(type: "TEXT", nullable: false),
                Latitude = table.Column<double>(type: "REAL", nullable: false),
                Longitude = table.Column<double>(type: "REAL", nullable: false),
                NameKey = table.Column<string>(type: "TEXT", nullable: false),
                RegionKey = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_Cities", city => city.Id));

        migrationBuilder.CreateIndex(
            name: "IX_Cities_NameKey_RegionKey",
            table: "Cities",
            columns: ["NameKey", "RegionKey"],
            unique: true);

        migrationBuilder.InsertData(
            table: "Cities",
            columns: ["Id", "Name", "Region", "Latitude", "Longitude", "NameKey", "RegionKey"],
            columnTypes: ["INTEGER", "TEXT", "TEXT", "REAL", "REAL", "TEXT", "TEXT"],
            values: new object[,]
            {
                { 1, "Москва", "Москва", 55.7558, 37.6176, "МОСКВА", "МОСКВА" },
                { 2, "Санкт-Петербург", "Санкт-Петербург", 59.9343, 30.3351, "САНКТ-ПЕТЕРБУРГ", "САНКТ-ПЕТЕРБУРГ" },
                { 3, "Казань", "Республика Татарстан", 55.7961, 49.1064, "КАЗАНЬ", "РЕСПУБЛИКА ТАТАРСТАН" },
                { 4, "Екатеринбург", "Свердловская область", 56.8389, 60.6057, "ЕКАТЕРИНБУРГ", "СВЕРДЛОВСКАЯ ОБЛАСТЬ" },
                { 5, "Владивосток", "Приморский край", 43.1155, 131.8855, "ВЛАДИВОСТОК", "ПРИМОРСКИЙ КРАЙ" }
            });
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("Cities");
}
