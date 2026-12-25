using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWebRefundPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_MoneyTransactions_Kind",
                table: "MoneyTransactions");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_WebRefundDues_BranchId_Id",
                table: "WebRefundDues",
                columns: new[] { "BranchId", "Id" });

            migrationBuilder.CreateTable(
                name: "WebRefundPayments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    DueId = table.Column<long>(type: "bigint", nullable: false),
                    PaymentKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    AccountId = table.Column<long>(type: "bigint", nullable: false),
                    ShiftId = table.Column<long>(type: "bigint", nullable: true),
                    MoneyTransactionId = table.Column<long>(type: "bigint", nullable: false),
                    PostedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ActorId = table.Column<int>(type: "int", nullable: false),
                    Reference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, collation: "Latin1_General_100_BIN2")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebRefundPayments", x => x.Id);
                    table.CheckConstraint("CK_WebRefundPayments_Amount", "[Amount] > 0 AND LEN([Reference]) > 0 AND [PaymentKey] <> '00000000-0000-0000-0000-000000000000'");
                    table.ForeignKey(
                        name: "FK_WebRefundPayments_MoneyAccounts_BranchId_AccountId",
                        columns: x => new { x.BranchId, x.AccountId },
                        principalTable: "MoneyAccounts",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebRefundPayments_MoneyTransactions_BranchId_MoneyTransactionId",
                        columns: x => new { x.BranchId, x.MoneyTransactionId },
                        principalTable: "MoneyTransactions",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebRefundPayments_Shifts_ShiftId",
                        column: x => x.ShiftId,
                        principalTable: "Shifts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebRefundPayments_Users_ActorId",
                        column: x => x.ActorId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebRefundPayments_WebRefundDues_BranchId_DueId",
                        columns: x => new { x.BranchId, x.DueId },
                        principalTable: "WebRefundDues",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebRefusalBalances",
                columns: table => new
                {
                    ShipmentReturnId = table.Column<long>(type: "bigint", nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    OrderId = table.Column<long>(type: "bigint", nullable: false),
                    ClosureEventId = table.Column<long>(type: "bigint", nullable: false),
                    ChargeAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    AppliedFromPrepayment = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ResolutionEventId = table.Column<long>(type: "bigint", nullable: true),
                    LateReceiptDueId = table.Column<long>(type: "bigint", nullable: true),
                    AppliedFromLateReceipt = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebRefusalBalances", x => x.ShipmentReturnId);
                    table.CheckConstraint("CK_WebRefusalBalances_Resolution", "[ChargeAmount] >= [AppliedFromPrepayment] AND [AppliedFromPrepayment] >= 0 AND (([LateReceiptDueId] IS NULL AND [AppliedFromLateReceipt] = 0) OR ([LateReceiptDueId] IS NOT NULL AND [ResolutionEventId] IS NOT NULL AND [AppliedFromLateReceipt] > 0 AND [AppliedFromLateReceipt] = [ChargeAmount] - [AppliedFromPrepayment]))");
                    table.ForeignKey(
                        name: "FK_WebRefusalBalances_ShipmentReturns_ShipmentReturnId",
                        column: x => x.ShipmentReturnId,
                        principalTable: "ShipmentReturns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebRefusalBalances_WebOrderEvents_ClosureEventId",
                        column: x => x.ClosureEventId,
                        principalTable: "WebOrderEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebRefusalBalances_WebOrderEvents_ResolutionEventId",
                        column: x => x.ResolutionEventId,
                        principalTable: "WebOrderEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebRefusalBalances_WebOrders_BranchId_OrderId",
                        columns: x => new { x.BranchId, x.OrderId },
                        principalTable: "WebOrders",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebRefusalBalances_WebRefundDues_BranchId_LateReceiptDueId",
                        columns: x => new { x.BranchId, x.LateReceiptDueId },
                        principalTable: "WebRefundDues",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_MoneyTransactions_Kind",
                table: "MoneyTransactions",
                sql: "[Kind] BETWEEN 1 AND 15");

            // Older refusals already recorded the cost, applied prepayment and closure evidence.
            migrationBuilder.Sql("""
                INSERT INTO [dbo].[WebRefusalBalances]
                    ([ShipmentReturnId], [BranchId], [OrderId], [ClosureEventId], [ChargeAmount],
                     [AppliedFromPrepayment], [AppliedFromLateReceipt])
                SELECT r.[Id], f.[BranchId], f.[OrderId], e.[Id], c.[Charge],
                    CASE WHEN s.[PaidAtDispatch] < c.[Charge] THEN s.[PaidAtDispatch] ELSE c.[Charge] END, 0
                FROM [dbo].[ShipmentReturns] AS r
                INNER JOIN [dbo].[ShippingOrders] AS s
                    ON s.[Id] = r.[ShippingOrderId] AND s.[BranchId] = r.[BranchId]
                INNER JOIN [dbo].[WebFulfillments] AS f
                    ON f.[ShippingOrderId] = s.[Id] AND f.[BranchId] = s.[BranchId]
                INNER JOIN [dbo].[WebOrderEvents] AS e
                    ON e.[BranchId] = f.[BranchId] AND e.[OrderId] = f.[OrderId]
                    AND e.[EventKey] = r.[WebCorrectionKey] AND e.[Kind] = 'ShippingReturnConfirmed'
                CROSS APPLY (VALUES (CASE WHEN r.[LossBearer] = 2
                    THEN r.[OutboundActual] + r.[ReturnActual] ELSE 0 END)) AS c ([Charge])
                WHERE s.[SourceKind] = 2 AND s.[Status] = 6
                    AND r.[CostsConfirmedAtUtc] IS NOT NULL
                    AND r.[OutboundActual] IS NOT NULL AND r.[ReturnActual] IS NOT NULL;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_WebRefundPayments_AccountId_Reference",
                table: "WebRefundPayments",
                columns: new[] { "AccountId", "Reference" },
                unique: true,
                filter: "[ShiftId] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WebRefundPayments_ActorId",
                table: "WebRefundPayments",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_WebRefundPayments_BranchId_AccountId",
                table: "WebRefundPayments",
                columns: new[] { "BranchId", "AccountId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebRefundPayments_BranchId_DueId",
                table: "WebRefundPayments",
                columns: new[] { "BranchId", "DueId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebRefundPayments_BranchId_MoneyTransactionId",
                table: "WebRefundPayments",
                columns: new[] { "BranchId", "MoneyTransactionId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebRefundPayments_MoneyTransactionId",
                table: "WebRefundPayments",
                column: "MoneyTransactionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebRefundPayments_PaymentKey",
                table: "WebRefundPayments",
                column: "PaymentKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebRefundPayments_ShiftId",
                table: "WebRefundPayments",
                column: "ShiftId");

            migrationBuilder.CreateIndex(
                name: "IX_WebRefusalBalances_BranchId_LateReceiptDueId",
                table: "WebRefusalBalances",
                columns: new[] { "BranchId", "LateReceiptDueId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebRefusalBalances_BranchId_OrderId",
                table: "WebRefusalBalances",
                columns: new[] { "BranchId", "OrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebRefusalBalances_ClosureEventId",
                table: "WebRefusalBalances",
                column: "ClosureEventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebRefusalBalances_ResolutionEventId",
                table: "WebRefusalBalances",
                column: "ResolutionEventId",
                unique: true,
                filter: "[ResolutionEventId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [dbo].[MoneyTransactions] WHERE [Kind] = 15)
                    OR EXISTS (SELECT 1 FROM [dbo].[WebRefusalBalances] WHERE [ResolutionEventId] IS NOT NULL)
                    THROW 51000, 'Cannot remove web refund records after a payment or refusal resolution.', 1;
                """);

            migrationBuilder.DropTable(
                name: "WebRefundPayments");

            migrationBuilder.DropTable(
                name: "WebRefusalBalances");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_WebRefundDues_BranchId_Id",
                table: "WebRefundDues");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MoneyTransactions_Kind",
                table: "MoneyTransactions");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MoneyTransactions_Kind",
                table: "MoneyTransactions",
                sql: "[Kind] BETWEEN 1 AND 14");
        }
    }
}
