using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWebPromotionReturnHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ConfirmedAtUtc",
                table: "WebBenefitReservations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WebPriceReturns",
                columns: table => new
                {
                    PriceLineId = table.Column<long>(type: "bigint", nullable: false),
                    EventKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebPriceReturns", x => new { x.PriceLineId, x.EventKey });
                    table.CheckConstraint("CK_WebPriceReturns_Quantity", "[Quantity] >= 0 AND LEN([EventKey]) > 0");
                    table.ForeignKey(
                        name: "FK_WebPriceReturns_PriceLines_PriceLineId",
                        column: x => x.PriceLineId,
                        principalTable: "PriceLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebPriceReturns_OccurredAtUtc",
                table: "WebPriceReturns",
                column: "OccurredAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WebPriceReturns");

            migrationBuilder.DropColumn(
                name: "ConfirmedAtUtc",
                table: "WebBenefitReservations");
        }
    }
}
