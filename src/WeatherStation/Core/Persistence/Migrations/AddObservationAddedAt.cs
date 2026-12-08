using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace WeatherStation.Core.Persistence.Migrations;

[DbContext(typeof(WeatherStationDatabase))]
[Migration("20261208000000_AddObservationAddedAt")]
internal sealed class AddObservationAddedAt : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<long>(name: "AddedAtUtcTicks", table: "Observations", type: "INTEGER", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""ALTER TABLE "Observations" DROP COLUMN "AddedAtUtcTicks";""");
}
