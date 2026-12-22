using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWebDeliveredReturns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "CorrectionId",
                table: "WebRefundDues",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WebCorrections",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    OrderId = table.Column<long>(type: "bigint", nullable: false),
                    FulfillmentId = table.Column<long>(type: "bigint", nullable: false),
                    ShippingOrderId = table.Column<long>(type: "bigint", nullable: false),
                    CorrectionKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestDigest = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    GoodsRefund = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    DeliveryFeeRefund = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    DeliveryRefundReason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    ActorId = table.Column<int>(type: "int", nullable: false),
                    PostedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebCorrections", x => x.Id);
                    table.UniqueConstraint("AK_WebCorrections_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.CheckConstraint("CK_WebCorrections_Amounts", "[GoodsRefund] >= 0 AND [DeliveryFeeRefund] >= 0 AND (([DeliveryFeeRefund] = 0 AND [DeliveryRefundReason] IS NULL) OR ([DeliveryFeeRefund] > 0 AND LEN([DeliveryRefundReason]) > 0 AND [DeliveryRefundReason] IS NOT NULL))");
                    table.ForeignKey(
                        name: "FK_WebCorrections_ShippingOrders_ShippingOrderId_BranchId",
                        columns: x => new { x.ShippingOrderId, x.BranchId },
                        principalTable: "ShippingOrders",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebCorrections_Users_ActorId",
                        column: x => x.ActorId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebCorrections_WebFulfillments_BranchId_FulfillmentId",
                        columns: x => new { x.BranchId, x.FulfillmentId },
                        principalTable: "WebFulfillments",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebCorrections_WebOrders_BranchId_OrderId",
                        columns: x => new { x.BranchId, x.OrderId },
                        principalTable: "WebOrders",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebReturnLines",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CorrectionId = table.Column<long>(type: "bigint", nullable: false),
                    FulfillmentLineId = table.Column<long>(type: "bigint", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    Disposition = table.Column<int>(type: "int", nullable: false),
                    NetRefund = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    RestoredCost = table.Column<decimal>(type: "decimal(28,4)", precision: 28, scale: 4, nullable: false),
                    CostUnknown = table.Column<bool>(type: "bit", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebReturnLines", x => x.Id);
                    table.CheckConstraint("CK_WebReturnLines_Amounts", "[Quantity] > 0 AND [Disposition] IN (1, 2) AND [NetRefund] >= 0 AND [RestoredCost] >= 0");
                    table.ForeignKey(
                        name: "FK_WebReturnLines_WebCorrections_CorrectionId",
                        column: x => x.CorrectionId,
                        principalTable: "WebCorrections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebReturnLines_WebFulfillmentLines_FulfillmentLineId",
                        column: x => x.FulfillmentLineId,
                        principalTable: "WebFulfillmentLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebReturnUnits",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ReturnLineId = table.Column<long>(type: "bigint", nullable: false),
                    FulfillmentUnitId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebReturnUnits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WebReturnUnits_WebFulfillmentUnits_FulfillmentUnitId",
                        column: x => x.FulfillmentUnitId,
                        principalTable: "WebFulfillmentUnits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebReturnUnits_WebReturnLines_ReturnLineId",
                        column: x => x.ReturnLineId,
                        principalTable: "WebReturnLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebRefundDues_BranchId_CorrectionId",
                table: "WebRefundDues",
                columns: new[] { "BranchId", "CorrectionId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebCorrections_ActorId",
                table: "WebCorrections",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_WebCorrections_BranchId_FulfillmentId",
                table: "WebCorrections",
                columns: new[] { "BranchId", "FulfillmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebCorrections_BranchId_OrderId",
                table: "WebCorrections",
                columns: new[] { "BranchId", "OrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebCorrections_OrderId_CorrectionKey",
                table: "WebCorrections",
                columns: new[] { "OrderId", "CorrectionKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebCorrections_ShippingOrderId_BranchId",
                table: "WebCorrections",
                columns: new[] { "ShippingOrderId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebReturnLines_CorrectionId_FulfillmentLineId_Disposition",
                table: "WebReturnLines",
                columns: new[] { "CorrectionId", "FulfillmentLineId", "Disposition" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebReturnLines_FulfillmentLineId",
                table: "WebReturnLines",
                column: "FulfillmentLineId");

            migrationBuilder.CreateIndex(
                name: "IX_WebReturnUnits_FulfillmentUnitId",
                table: "WebReturnUnits",
                column: "FulfillmentUnitId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebReturnUnits_ReturnLineId",
                table: "WebReturnUnits",
                column: "ReturnLineId");

            migrationBuilder.AddForeignKey(
                name: "FK_WebRefundDues_WebCorrections_BranchId_CorrectionId",
                table: "WebRefundDues",
                columns: new[] { "BranchId", "CorrectionId" },
                principalTable: "WebCorrections",
                principalColumns: new[] { "BranchId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_WebRefundDues_WebCorrections_BranchId_CorrectionId",
                table: "WebRefundDues");

            migrationBuilder.DropTable(
                name: "WebReturnUnits");

            migrationBuilder.DropTable(
                name: "WebReturnLines");

            migrationBuilder.DropTable(
                name: "WebCorrections");

            migrationBuilder.DropIndex(
                name: "IX_WebRefundDues_BranchId_CorrectionId",
                table: "WebRefundDues");

            migrationBuilder.DropColumn(
                name: "CorrectionId",
                table: "WebRefundDues");
        }
    }
}
