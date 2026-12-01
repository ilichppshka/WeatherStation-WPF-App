using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace WeatherStation.Core.Persistence.Migrations;

[DbContext(typeof(WeatherStationDatabase))]
[Migration("20261201000000_AddObservations")]
internal sealed class AddObservations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Observations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                CityId = table.Column<int>(type: "INTEGER", nullable: false),
                ObservedAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                OffsetMinutes = table.Column<int>(type: "INTEGER", nullable: false),
                Source = table.Column<int>(type: "INTEGER", nullable: false),
                Temperature = table.Column<double>(type: "REAL", nullable: true),
                Humidity = table.Column<double>(type: "REAL", nullable: true),
                WindSpeed = table.Column<double>(type: "REAL", nullable: true),
                Note = table.Column<string>(type: "TEXT", nullable: false),
                NoteKey = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Observations", row => row.Id);
                table.ForeignKey("FK_Observations_Cities_CityId", row => row.CityId, "Cities", "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Tags",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false).Annotation("Sqlite:Autoincrement", true),
                Name = table.Column<string>(type: "TEXT", nullable: false),
                NameKey = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_Tags", row => row.Id));

        migrationBuilder.CreateTable(
            name: "ObservationTags",
            columns: table => new
            {
                ObservationId = table.Column<Guid>(type: "TEXT", nullable: false),
                TagId = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ObservationTags", row => new { row.ObservationId, row.TagId });
                table.ForeignKey("FK_ObservationTags_Observations_ObservationId", row => row.ObservationId, "Observations", "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_ObservationTags_Tags_TagId", row => row.TagId, "Tags", "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex("IX_Observations_CityId_ObservedAtUtcTicks", "Observations", ["CityId", "ObservedAtUtcTicks"]);
        migrationBuilder.CreateIndex("IX_Tags_NameKey", "Tags", "NameKey", unique: true);
        migrationBuilder.CreateIndex("IX_ObservationTags_TagId", "ObservationTags", "TagId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("ObservationTags");
        migrationBuilder.DropTable("Observations");
        migrationBuilder.DropTable("Tags");
    }
}
