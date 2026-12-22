using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWebOrderLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PendingQuoteId",
                table: "WebOrders",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "AttemptId",
                table: "WebOrderEvents",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                table: "WebOrderEvents",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StaffId",
                table: "WebOrderEvents",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "OrderId",
                table: "WebCheckoutQuotes",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebCheckoutQuotes_BranchId_OrderId",
                table: "WebCheckoutQuotes",
                columns: new[] { "BranchId", "OrderId" });

            migrationBuilder.AddForeignKey(
                name: "FK_WebCheckoutQuotes_WebOrders_BranchId_OrderId",
                table: "WebCheckoutQuotes",
                columns: new[] { "BranchId", "OrderId" },
                principalTable: "WebOrders",
                principalColumns: new[] { "BranchId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_WebCheckoutQuotes_WebOrders_BranchId_OrderId",
                table: "WebCheckoutQuotes");

            migrationBuilder.DropIndex(
                name: "IX_WebCheckoutQuotes_BranchId_OrderId",
                table: "WebCheckoutQuotes");

            migrationBuilder.DropColumn(
                name: "PendingQuoteId",
                table: "WebOrders");

            migrationBuilder.DropColumn(
                name: "AttemptId",
                table: "WebOrderEvents");

            migrationBuilder.DropColumn(
                name: "Reason",
                table: "WebOrderEvents");

            migrationBuilder.DropColumn(
                name: "StaffId",
                table: "WebOrderEvents");

            migrationBuilder.DropColumn(
                name: "OrderId",
                table: "WebCheckoutQuotes");
        }
    }
}
