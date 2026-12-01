using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddShiftListIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Shifts_BranchId",
                table: "Shifts");

            migrationBuilder.CreateIndex(
                name: "IX_Shifts_BranchId_OpenedAtUtc",
                table: "Shifts",
                columns: new[] { "BranchId", "OpenedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Shifts_CashierId_OpenedAtUtc",
                table: "Shifts",
                columns: new[] { "CashierId", "OpenedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Shifts_OpenedAtUtc",
                table: "Shifts",
                column: "OpenedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_Shifts_TerminalId_OpenedAtUtc",
                table: "Shifts",
                columns: new[] { "TerminalId", "OpenedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Shifts_BranchId_OpenedAtUtc",
                table: "Shifts");

            migrationBuilder.DropIndex(
                name: "IX_Shifts_CashierId_OpenedAtUtc",
                table: "Shifts");

            migrationBuilder.DropIndex(
                name: "IX_Shifts_OpenedAtUtc",
                table: "Shifts");

            migrationBuilder.DropIndex(
                name: "IX_Shifts_TerminalId_OpenedAtUtc",
                table: "Shifts");

            migrationBuilder.CreateIndex(
                name: "IX_Shifts_BranchId",
                table: "Shifts",
                column: "BranchId");
        }
    }
}
