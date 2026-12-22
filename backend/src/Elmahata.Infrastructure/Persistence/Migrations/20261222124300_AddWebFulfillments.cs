using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWebFulfillments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WebFulfillments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    OrderId = table.Column<long>(type: "bigint", nullable: false),
                    AttemptId = table.Column<long>(type: "bigint", nullable: false),
                    ShippingOrderId = table.Column<long>(type: "bigint", nullable: false),
                    ExecutedById = table.Column<int>(type: "int", nullable: false),
                    ExecutedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebFulfillments", x => x.Id);
                    table.UniqueConstraint("AK_WebFulfillments_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.ForeignKey(
                        name: "FK_WebFulfillments_ShippingOrders_ShippingOrderId",
                        column: x => x.ShippingOrderId,
                        principalTable: "ShippingOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebFulfillments_Users_ExecutedById",
                        column: x => x.ExecutedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebFulfillments_WebOrderAttempts_BranchId_AttemptId",
                        columns: x => new { x.BranchId, x.AttemptId },
                        principalTable: "WebOrderAttempts",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebFulfillments_WebOrders_BranchId_OrderId",
                        columns: x => new { x.BranchId, x.OrderId },
                        principalTable: "WebOrders",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebFulfillmentLines",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    FulfillmentId = table.Column<long>(type: "bigint", nullable: false),
                    PriceLineId = table.Column<long>(type: "bigint", nullable: false),
                    VariantId = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    NetAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    TotalCost = table.Column<decimal>(type: "decimal(28,4)", precision: 28, scale: 4, nullable: false),
                    CostUnknown = table.Column<bool>(type: "bit", nullable: false),
                    SerialTracked = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebFulfillmentLines", x => x.Id);
                    table.UniqueConstraint("AK_WebFulfillmentLines_BranchId_FulfillmentId_Id", x => new { x.BranchId, x.FulfillmentId, x.Id });
                    table.CheckConstraint("CK_WebFulfillmentLines_Amounts", "[Quantity] > 0 AND [NetAmount] >= 0 AND [TotalCost] >= 0");
                    table.ForeignKey(
                        name: "FK_WebFulfillmentLines_PriceLines_PriceLineId",
                        column: x => x.PriceLineId,
                        principalTable: "PriceLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebFulfillmentLines_ProductVariants_VariantId",
                        column: x => x.VariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebFulfillmentLines_WebFulfillments_BranchId_FulfillmentId",
                        columns: x => new { x.BranchId, x.FulfillmentId },
                        principalTable: "WebFulfillments",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebFulfillmentUnits",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    FulfillmentId = table.Column<long>(type: "bigint", nullable: false),
                    FulfillmentLineId = table.Column<long>(type: "bigint", nullable: false),
                    ProductUnitId = table.Column<long>(type: "bigint", nullable: false),
                    Serial1Snapshot = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Serial2Snapshot = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ActualCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    NetShare = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebFulfillmentUnits", x => x.Id);
                    table.CheckConstraint("CK_WebFulfillmentUnits_Amounts", "[ActualCost] >= 0 AND [NetShare] >= 0");
                    table.ForeignKey(
                        name: "FK_WebFulfillmentUnits_ProductUnits_ProductUnitId",
                        column: x => x.ProductUnitId,
                        principalTable: "ProductUnits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebFulfillmentUnits_WebFulfillmentLines_BranchId_FulfillmentId_FulfillmentLineId",
                        columns: x => new { x.BranchId, x.FulfillmentId, x.FulfillmentLineId },
                        principalTable: "WebFulfillmentLines",
                        principalColumns: new[] { "BranchId", "FulfillmentId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebFulfillmentLines_PriceLineId",
                table: "WebFulfillmentLines",
                column: "PriceLineId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebFulfillmentLines_VariantId",
                table: "WebFulfillmentLines",
                column: "VariantId");

            migrationBuilder.CreateIndex(
                name: "IX_WebFulfillments_AttemptId",
                table: "WebFulfillments",
                column: "AttemptId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebFulfillments_BranchId_AttemptId",
                table: "WebFulfillments",
                columns: new[] { "BranchId", "AttemptId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebFulfillments_BranchId_OrderId",
                table: "WebFulfillments",
                columns: new[] { "BranchId", "OrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebFulfillments_ExecutedById",
                table: "WebFulfillments",
                column: "ExecutedById");

            migrationBuilder.CreateIndex(
                name: "IX_WebFulfillments_OrderId",
                table: "WebFulfillments",
                column: "OrderId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebFulfillments_ShippingOrderId",
                table: "WebFulfillments",
                column: "ShippingOrderId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebFulfillmentUnits_BranchId_FulfillmentId_FulfillmentLineId",
                table: "WebFulfillmentUnits",
                columns: new[] { "BranchId", "FulfillmentId", "FulfillmentLineId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebFulfillmentUnits_FulfillmentId_ProductUnitId",
                table: "WebFulfillmentUnits",
                columns: new[] { "FulfillmentId", "ProductUnitId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebFulfillmentUnits_ProductUnitId",
                table: "WebFulfillmentUnits",
                column: "ProductUnitId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WebFulfillmentUnits");

            migrationBuilder.DropTable(
                name: "WebFulfillmentLines");

            migrationBuilder.DropTable(
                name: "WebFulfillments");
        }
    }
}
