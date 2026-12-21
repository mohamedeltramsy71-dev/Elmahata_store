using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWebCartsAndFavorites : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WebCarts",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    AccountId = table.Column<int>(type: "int", nullable: true),
                    GuestSessionId = table.Column<long>(type: "bigint", nullable: true),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    MergedIntoCartId = table.Column<long>(type: "bigint", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebCarts", x => x.Id);
                    table.UniqueConstraint("AK_WebCarts_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.CheckConstraint("CK_WebCarts_Owner", "([AccountId] IS NOT NULL AND [GuestSessionId] IS NULL)\nOR ([AccountId] IS NULL AND [GuestSessionId] IS NOT NULL)");
                    table.CheckConstraint("CK_WebCarts_Status", "([Status] = 1 AND [MergedIntoCartId] IS NULL)\nOR ([Status] = 2 AND [GuestSessionId] IS NOT NULL AND [MergedIntoCartId] IS NOT NULL AND [MergedIntoCartId] <> [Id])");
                    table.ForeignKey(
                        name: "FK_WebCarts_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebCarts_CustomerAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "CustomerAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebCarts_WebCarts_BranchId_MergedIntoCartId",
                        columns: x => new { x.BranchId, x.MergedIntoCartId },
                        principalTable: "WebCarts",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebCarts_WebGuestSessions_BranchId_GuestSessionId",
                        columns: x => new { x.BranchId, x.GuestSessionId },
                        principalTable: "WebGuestSessions",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebFavorites",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    AccountId = table.Column<int>(type: "int", nullable: false),
                    ListingId = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebFavorites", x => x.Id);
                    table.UniqueConstraint("AK_WebFavorites_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.ForeignKey(
                        name: "FK_WebFavorites_CustomerAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "CustomerAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebFavorites_WebListings_BranchId_ListingId",
                        columns: x => new { x.BranchId, x.ListingId },
                        principalTable: "WebListings",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebCartItems",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    CartId = table.Column<long>(type: "bigint", nullable: false),
                    ListingVariantId = table.Column<long>(type: "bigint", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    IsExtra = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebCartItems", x => x.Id);
                    table.UniqueConstraint("AK_WebCartItems_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.CheckConstraint("CK_WebCartItems_Quantity", "[Quantity] BETWEEN 1 AND 1000000 AND ([IsExtra] = 0 OR [Quantity] = 1)");
                    table.ForeignKey(
                        name: "FK_WebCartItems_WebCarts_BranchId_CartId",
                        columns: x => new { x.BranchId, x.CartId },
                        principalTable: "WebCarts",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebCartItems_WebListingVariants_BranchId_ListingVariantId",
                        columns: x => new { x.BranchId, x.ListingVariantId },
                        principalTable: "WebListingVariants",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebCartItems_BranchId_CartId",
                table: "WebCartItems",
                columns: new[] { "BranchId", "CartId" },
                unique: true,
                filter: "[IsExtra] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_WebCartItems_BranchId_CartId_ListingVariantId_IsExtra",
                table: "WebCartItems",
                columns: new[] { "BranchId", "CartId", "ListingVariantId", "IsExtra" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebCartItems_BranchId_ListingVariantId",
                table: "WebCartItems",
                columns: new[] { "BranchId", "ListingVariantId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebCarts_AccountId",
                table: "WebCarts",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_WebCarts_BranchId_AccountId",
                table: "WebCarts",
                columns: new[] { "BranchId", "AccountId" },
                unique: true,
                filter: "[Status] = 1 AND [AccountId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WebCarts_BranchId_GuestSessionId",
                table: "WebCarts",
                columns: new[] { "BranchId", "GuestSessionId" },
                unique: true,
                filter: "[Status] = 1 AND [GuestSessionId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WebCarts_BranchId_MergedIntoCartId",
                table: "WebCarts",
                columns: new[] { "BranchId", "MergedIntoCartId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebFavorites_AccountId",
                table: "WebFavorites",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_WebFavorites_BranchId_AccountId_ListingId",
                table: "WebFavorites",
                columns: new[] { "BranchId", "AccountId", "ListingId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebFavorites_BranchId_ListingId",
                table: "WebFavorites",
                columns: new[] { "BranchId", "ListingId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WebCartItems");

            migrationBuilder.DropTable(
                name: "WebFavorites");

            migrationBuilder.DropTable(
                name: "WebCarts");
        }
    }
}
