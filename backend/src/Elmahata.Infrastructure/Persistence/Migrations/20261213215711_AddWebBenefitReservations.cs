using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWebBenefitReservations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WebBenefitReservations",
                columns: table => new
                {
                    PriceDocumentId = table.Column<long>(type: "bigint", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebBenefitReservations", x => x.PriceDocumentId);
                    table.CheckConstraint("CK_WebBenefitReservations_Status", "[Status] BETWEEN 1 AND 4");
                    table.ForeignKey(
                        name: "FK_WebBenefitReservations_PriceDocuments_PriceDocumentId",
                        column: x => x.PriceDocumentId,
                        principalTable: "PriceDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebBenefitReservations_Status_ExpiresAtUtc",
                table: "WebBenefitReservations",
                columns: new[] { "Status", "ExpiresAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WebBenefitReservations");
        }
    }
}
