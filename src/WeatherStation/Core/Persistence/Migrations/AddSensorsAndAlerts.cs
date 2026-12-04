using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace WeatherStation.Core.Persistence.Migrations;

[DbContext(typeof(WeatherStationDatabase))]
[Migration("20261204000000_AddSensorsAndAlerts")]
internal sealed class AddSensorsAndAlerts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Sensors",
            columns: table => new
            {
                CityId = table.Column<int>(type: "INTEGER", nullable: false),
                Metric = table.Column<int>(type: "INTEGER", nullable: false),
                Direction = table.Column<int>(type: "INTEGER", nullable: true),
                ThresholdValue = table.Column<double>(type: "REAL", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Sensors", row => new { row.CityId, row.Metric });
                table.ForeignKey("FK_Sensors_Cities_CityId", row => row.CityId, "Cities", "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Alerts",
            columns: table => new
            {
                ObservationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Metric = table.Column<int>(type: "INTEGER", nullable: false),
                CityId = table.Column<int>(type: "INTEGER", nullable: false),
                Measurement = table.Column<double>(type: "REAL", nullable: false),
                Direction = table.Column<int>(type: "INTEGER", nullable: false),
                ThresholdValue = table.Column<double>(type: "REAL", nullable: false),
                TriggeredAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Alerts", row => new { row.ObservationId, row.Metric });
                table.ForeignKey("FK_Alerts_Cities_CityId", row => row.CityId, "Cities", "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_Alerts_Observations_ObservationId", row => row.ObservationId, "Observations", "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex("IX_Alerts_CityId", "Alerts", "CityId");
        migrationBuilder.CreateIndex("IX_Alerts_TriggeredAtUtcTicks", "Alerts", "TriggeredAtUtcTicks");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("Alerts");
        migrationBuilder.DropTable("Sensors");
    }
}
