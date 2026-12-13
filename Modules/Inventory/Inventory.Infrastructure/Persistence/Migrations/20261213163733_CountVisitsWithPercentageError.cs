using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CountVisitsWithPercentageError : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ape_sample_count",
                schema: "inventory",
                table: "consumption_calibration",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Existing calibrations: count the visits whose actual use was above zero and taught them (a positive
            // base quantity), at most the samples they have
            migrationBuilder.Sql("""
                UPDATE inventory.consumption_calibration c
                SET ape_sample_count = LEAST(s.n, c.sample_count)
                FROM (
                    SELECT bc.studio_id, l.service_id, l.item_id, count(*)::int AS n
                    FROM inventory.booking_consumption_line l
                    JOIN inventory.booking_consumption bc ON bc.id = l.consumption_id
                    WHERE l.actual_quantity > 0 AND l.base_quantity > 0
                    GROUP BY bc.studio_id, l.service_id, l.item_id
                ) s
                WHERE c.studio_id = s.studio_id AND c.service_id = s.service_id AND c.item_id = s.item_id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ape_sample_count",
                schema: "inventory",
                table: "consumption_calibration");
        }
    }
}
