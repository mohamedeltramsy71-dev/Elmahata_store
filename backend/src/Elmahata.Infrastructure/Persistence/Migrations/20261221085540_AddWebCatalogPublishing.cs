using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWebCatalogPublishing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WebCategories",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    ParentId = table.Column<long>(type: "bigint", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Slug = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebCategories", x => x.Id);
                    table.UniqueConstraint("AK_WebCategories_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.ForeignKey(
                        name: "FK_WebCategories_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebCategories_WebCategories_BranchId_ParentId",
                        columns: x => new { x.BranchId, x.ParentId },
                        principalTable: "WebCategories",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebListings",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    CategoryId = table.Column<long>(type: "bigint", nullable: false),
                    Slug = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    PublishedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    HiddenAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebListings", x => x.Id);
                    table.UniqueConstraint("AK_WebListings_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.ForeignKey(
                        name: "FK_WebListings_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebListings_WebCategories_BranchId_CategoryId",
                        columns: x => new { x.BranchId, x.CategoryId },
                        principalTable: "WebCategories",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebListingVariants",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    ListingId = table.Column<long>(type: "bigint", nullable: false),
                    VariantId = table.Column<int>(type: "int", nullable: false),
                    IsVisible = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebListingVariants", x => x.Id);
                    table.UniqueConstraint("AK_WebListingVariants_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.ForeignKey(
                        name: "FK_WebListingVariants_ProductVariants_VariantId",
                        column: x => x.VariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebListingVariants_WebListings_BranchId_ListingId",
                        columns: x => new { x.BranchId, x.ListingId },
                        principalTable: "WebListings",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebCategories_BranchId_ParentId",
                table: "WebCategories",
                columns: new[] { "BranchId", "ParentId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebCategories_BranchId_Slug",
                table: "WebCategories",
                columns: new[] { "BranchId", "Slug" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebListings_BranchId_CategoryId",
                table: "WebListings",
                columns: new[] { "BranchId", "CategoryId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebListings_BranchId_ProductId",
                table: "WebListings",
                columns: new[] { "BranchId", "ProductId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebListings_BranchId_Slug",
                table: "WebListings",
                columns: new[] { "BranchId", "Slug" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebListings_ProductId",
                table: "WebListings",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_WebListingVariants_BranchId_ListingId_VariantId",
                table: "WebListingVariants",
                columns: new[] { "BranchId", "ListingId", "VariantId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebListingVariants_VariantId",
                table: "WebListingVariants",
                column: "VariantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WebListingVariants");

            migrationBuilder.DropTable(
                name: "WebListings");

            migrationBuilder.DropTable(
                name: "WebCategories");
        }
    }
}
