using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWebReceiptsAndRefundDues : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_MoneyTransactions_Kind",
                table: "MoneyTransactions");

            migrationBuilder.CreateTable(
                name: "WebReceipts",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    OrderId = table.Column<long>(type: "bigint", nullable: false),
                    ProofId = table.Column<long>(type: "bigint", nullable: false),
                    WalletAccountId = table.Column<long>(type: "bigint", nullable: false),
                    NormalizedReference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, collation: "Latin1_General_100_BIN2"),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    MoneyTransactionId = table.Column<long>(type: "bigint", nullable: false),
                    VerifiedById = table.Column<int>(type: "int", nullable: false),
                    PostedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebReceipts", x => x.Id);
                    table.CheckConstraint("CK_WebReceipts_Amount", "[Amount] > 0");
                    table.ForeignKey(
                        name: "FK_WebReceipts_MoneyAccounts_WalletAccountId",
                        column: x => x.WalletAccountId,
                        principalTable: "MoneyAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebReceipts_MoneyTransactions_BranchId_MoneyTransactionId",
                        columns: x => new { x.BranchId, x.MoneyTransactionId },
                        principalTable: "MoneyTransactions",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebReceipts_Users_VerifiedById",
                        column: x => x.VerifiedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebReceipts_WebOrders_BranchId_OrderId",
                        columns: x => new { x.BranchId, x.OrderId },
                        principalTable: "WebOrders",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebReceipts_WebPaymentProofs_BranchId_ProofId",
                        columns: x => new { x.BranchId, x.ProofId },
                        principalTable: "WebPaymentProofs",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebRefundDues",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    OrderId = table.Column<long>(type: "bigint", nullable: false),
                    SourceEventId = table.Column<long>(type: "bigint", nullable: false),
                    ReasonKind = table.Column<byte>(type: "tinyint", nullable: false),
                    DueAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebRefundDues", x => x.Id);
                    table.CheckConstraint("CK_WebRefundDues_Amount", "[DueAmount] > 0");
                    table.ForeignKey(
                        name: "FK_WebRefundDues_WebOrderEvents_SourceEventId",
                        column: x => x.SourceEventId,
                        principalTable: "WebOrderEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebRefundDues_WebOrders_BranchId_OrderId",
                        columns: x => new { x.BranchId, x.OrderId },
                        principalTable: "WebOrders",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_MoneyTransactions_Kind",
                table: "MoneyTransactions",
                sql: "[Kind] BETWEEN 1 AND 14");

            migrationBuilder.CreateIndex(
                name: "IX_WebReceipts_BranchId_MoneyTransactionId",
                table: "WebReceipts",
                columns: new[] { "BranchId", "MoneyTransactionId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebReceipts_BranchId_OrderId",
                table: "WebReceipts",
                columns: new[] { "BranchId", "OrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebReceipts_BranchId_ProofId",
                table: "WebReceipts",
                columns: new[] { "BranchId", "ProofId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebReceipts_MoneyTransactionId",
                table: "WebReceipts",
                column: "MoneyTransactionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebReceipts_ProofId",
                table: "WebReceipts",
                column: "ProofId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebReceipts_VerifiedById",
                table: "WebReceipts",
                column: "VerifiedById");

            migrationBuilder.CreateIndex(
                name: "IX_WebReceipts_WalletAccountId_NormalizedReference",
                table: "WebReceipts",
                columns: new[] { "WalletAccountId", "NormalizedReference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebRefundDues_BranchId_OrderId",
                table: "WebRefundDues",
                columns: new[] { "BranchId", "OrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebRefundDues_SourceEventId_ReasonKind",
                table: "WebRefundDues",
                columns: new[] { "SourceEventId", "ReasonKind" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WebReceipts");

            migrationBuilder.DropTable(
                name: "WebRefundDues");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MoneyTransactions_Kind",
                table: "MoneyTransactions");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MoneyTransactions_Kind",
                table: "MoneyTransactions",
                sql: "[Kind] BETWEEN 1 AND 13");
        }
    }
}
