using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWebPaymentProofs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WebPaymentProofs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    OrderId = table.Column<long>(type: "bigint", nullable: false),
                    MediaId = table.Column<long>(type: "bigint", nullable: false),
                    DestinationWalletId = table.Column<long>(type: "bigint", nullable: false),
                    DeclaredAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    TransferReference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    NormalizedReference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, collation: "Latin1_General_100_BIN2"),
                    SubmittedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    ReviewedById = table.Column<int>(type: "int", nullable: true),
                    ReviewedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DecisionReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebPaymentProofs", x => x.Id);
                    table.UniqueConstraint("AK_WebPaymentProofs_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.CheckConstraint("CK_WebPaymentProofs_Amount", "[DeclaredAmount] > 0");
                    table.ForeignKey(
                        name: "FK_WebPaymentProofs_MoneyAccounts_DestinationWalletId",
                        column: x => x.DestinationWalletId,
                        principalTable: "MoneyAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebPaymentProofs_Users_ReviewedById",
                        column: x => x.ReviewedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebPaymentProofs_WebMedia_BranchId_MediaId",
                        columns: x => new { x.BranchId, x.MediaId },
                        principalTable: "WebMedia",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebPaymentProofs_WebOrders_BranchId_OrderId",
                        columns: x => new { x.BranchId, x.OrderId },
                        principalTable: "WebOrders",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebPaymentProofEvents",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    ProofId = table.Column<long>(type: "bigint", nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    StaffId = table.Column<int>(type: "int", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebPaymentProofEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WebPaymentProofEvents_Users_StaffId",
                        column: x => x.StaffId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebPaymentProofEvents_WebPaymentProofs_BranchId_ProofId",
                        columns: x => new { x.BranchId, x.ProofId },
                        principalTable: "WebPaymentProofs",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebPaymentProofEvents_BranchId_ProofId",
                table: "WebPaymentProofEvents",
                columns: new[] { "BranchId", "ProofId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebPaymentProofEvents_ProofId_Status",
                table: "WebPaymentProofEvents",
                columns: new[] { "ProofId", "Status" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebPaymentProofEvents_StaffId",
                table: "WebPaymentProofEvents",
                column: "StaffId");

            migrationBuilder.CreateIndex(
                name: "IX_WebPaymentProofs_BranchId_MediaId",
                table: "WebPaymentProofs",
                columns: new[] { "BranchId", "MediaId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebPaymentProofs_BranchId_OrderId",
                table: "WebPaymentProofs",
                columns: new[] { "BranchId", "OrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebPaymentProofs_BranchId_Status_Id",
                table: "WebPaymentProofs",
                columns: new[] { "BranchId", "Status", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_WebPaymentProofs_DestinationWalletId",
                table: "WebPaymentProofs",
                column: "DestinationWalletId");

            migrationBuilder.CreateIndex(
                name: "IX_WebPaymentProofs_MediaId",
                table: "WebPaymentProofs",
                column: "MediaId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebPaymentProofs_OrderId_DestinationWalletId_NormalizedReference",
                table: "WebPaymentProofs",
                columns: new[] { "OrderId", "DestinationWalletId", "NormalizedReference" },
                unique: true,
                filter: "[Status] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_WebPaymentProofs_ReviewedById",
                table: "WebPaymentProofs",
                column: "ReviewedById");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WebPaymentProofEvents");

            migrationBuilder.DropTable(
                name: "WebPaymentProofs");
        }
    }
}
