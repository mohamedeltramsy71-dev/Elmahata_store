using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddShipmentReturnInspection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "InspectedAtUtc",
                table: "ShipmentReturns",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProductUnitIds",
                table: "ShipmentReturnLines",
                type: "nvarchar(max)",
                nullable: false,
                defaultValueSql: "N'[]'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ShipmentReturns_Inspection",
                table: "ShipmentReturns",
                sql: "[InspectedAtUtc] IS NULL OR ([ReceivedAtUtc] IS NOT NULL AND [InspectedAtUtc] >= [ReceivedAtUtc])");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ShipmentReturns_Inspection",
                table: "ShipmentReturns");

            migrationBuilder.DropColumn(
                name: "InspectedAtUtc",
                table: "ShipmentReturns");

            migrationBuilder.DropColumn(
                name: "ProductUnitIds",
                table: "ShipmentReturnLines");
        }
    }
}
