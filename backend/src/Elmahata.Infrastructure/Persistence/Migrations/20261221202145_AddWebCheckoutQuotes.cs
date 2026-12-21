using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWebCheckoutQuotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WebCheckoutQuotes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    CartId = table.Column<long>(type: "bigint", nullable: false),
                    CartVersion = table.Column<byte[]>(type: "binary(8)", fixedLength: true, maxLength: 8, nullable: false),
                    AccountId = table.Column<int>(type: "int", nullable: true),
                    GuestSessionId = table.Column<long>(type: "bigint", nullable: true),
                    SavedAddressId = table.Column<long>(type: "bigint", nullable: true),
                    ExtraListingVariantId = table.Column<long>(type: "bigint", nullable: true),
                    CouponVersionId = table.Column<long>(type: "bigint", nullable: true),
                    Snapshot = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AcceptedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebCheckoutQuotes", x => x.Id);
                    table.CheckConstraint("CK_WebCheckoutQuotes_Owner", "([AccountId] IS NOT NULL AND [GuestSessionId] IS NULL) OR ([AccountId] IS NULL AND [GuestSessionId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_WebCheckoutQuotes_CustomerAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "CustomerAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebCheckoutQuotes_WebCarts_BranchId_CartId",
                        columns: x => new { x.BranchId, x.CartId },
                        principalTable: "WebCarts",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebCheckoutQuotes_WebGuestSessions_BranchId_GuestSessionId",
                        columns: x => new { x.BranchId, x.GuestSessionId },
                        principalTable: "WebGuestSessions",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebCheckoutQuotes_AccountId",
                table: "WebCheckoutQuotes",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_WebCheckoutQuotes_BranchId_CartId",
                table: "WebCheckoutQuotes",
                columns: new[] { "BranchId", "CartId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebCheckoutQuotes_BranchId_GuestSessionId",
                table: "WebCheckoutQuotes",
                columns: new[] { "BranchId", "GuestSessionId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebCheckoutQuotes_ExpiresAtUtc",
                table: "WebCheckoutQuotes",
                column: "ExpiresAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WebCheckoutQuotes");
        }
    }
}
