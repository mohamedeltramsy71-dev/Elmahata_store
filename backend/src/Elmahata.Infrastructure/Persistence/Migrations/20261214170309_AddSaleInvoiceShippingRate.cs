using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSaleInvoiceShippingRate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SaleInvoices_Delivery",
                table: "SaleInvoices");

            migrationBuilder.AddColumn<long>(
                name: "ShippingRateId",
                table: "SaleInvoices",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_SaleInvoices_ShippingRateId",
                table: "SaleInvoices",
                column: "ShippingRateId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SaleInvoices_Delivery",
                table: "SaleInvoices",
                sql: "[IsDelivery] = 1 OR ([DeliveryFee] = 0 AND [ShippingRateId] IS NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_SaleInvoices_ShippingRates_ShippingRateId",
                table: "SaleInvoices",
                column: "ShippingRateId",
                principalTable: "ShippingRates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SaleInvoices_ShippingRates_ShippingRateId",
                table: "SaleInvoices");

            migrationBuilder.DropIndex(
                name: "IX_SaleInvoices_ShippingRateId",
                table: "SaleInvoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SaleInvoices_Delivery",
                table: "SaleInvoices");

            migrationBuilder.DropColumn(
                name: "ShippingRateId",
                table: "SaleInvoices");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SaleInvoices_Delivery",
                table: "SaleInvoices",
                sql: "[IsDelivery] = 1 OR [DeliveryFee] = 0");
        }
    }
}
