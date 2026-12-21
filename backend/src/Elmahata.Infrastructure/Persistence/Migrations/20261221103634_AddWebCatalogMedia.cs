using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWebCatalogMedia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_WebListingVariants_BranchId_ListingId_Id",
                table: "WebListingVariants",
                columns: new[] { "BranchId", "ListingId", "Id" });

            migrationBuilder.CreateTable(
                name: "WebMedia",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    Purpose = table.Column<byte>(type: "tinyint", nullable: false),
                    ObjectKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    SizeBytes = table.Column<int>(type: "int", nullable: false),
                    UploadedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    OwnerAccountId = table.Column<int>(type: "int", nullable: true),
                    OwnerSessionId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebMedia", x => x.Id);
                    table.UniqueConstraint("AK_WebMedia_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.CheckConstraint("CK_WebMedia_Owner", "([Purpose] = 1 AND [OwnerAccountId] IS NULL AND [OwnerSessionId] IS NULL)\nOR ([Purpose] = 2 AND (\n    ([OwnerAccountId] IS NOT NULL AND [OwnerSessionId] IS NULL)\n    OR ([OwnerAccountId] IS NULL AND [OwnerSessionId] IS NOT NULL)))");
                    table.CheckConstraint("CK_WebMedia_Size", "[SizeBytes] BETWEEN 1 AND 5242880");
                    table.ForeignKey(
                        name: "FK_WebMedia_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebMedia_CustomerAccounts_OwnerAccountId",
                        column: x => x.OwnerAccountId,
                        principalTable: "CustomerAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebMedia_WebGuestSessions_BranchId_OwnerSessionId",
                        columns: x => new { x.BranchId, x.OwnerSessionId },
                        principalTable: "WebGuestSessions",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebCatalogImageContents",
                columns: table => new
                {
                    MediaId = table.Column<long>(type: "bigint", nullable: false),
                    Bytes = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebCatalogImageContents", x => x.MediaId);
                    table.ForeignKey(
                        name: "FK_WebCatalogImageContents_WebMedia_MediaId",
                        column: x => x.MediaId,
                        principalTable: "WebMedia",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebPaymentProofContents",
                columns: table => new
                {
                    MediaId = table.Column<long>(type: "bigint", nullable: false),
                    Bytes = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebPaymentProofContents", x => x.MediaId);
                    table.ForeignKey(
                        name: "FK_WebPaymentProofContents_WebMedia_MediaId",
                        column: x => x.MediaId,
                        principalTable: "WebMedia",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebProductImages",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    ListingId = table.Column<long>(type: "bigint", nullable: false),
                    ListingVariantId = table.Column<long>(type: "bigint", nullable: true),
                    MediaId = table.Column<long>(type: "bigint", nullable: false),
                    AltText = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsCover = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebProductImages", x => x.Id);
                    table.UniqueConstraint("AK_WebProductImages_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.ForeignKey(
                        name: "FK_WebProductImages_WebListingVariants_BranchId_ListingId_ListingVariantId",
                        columns: x => new { x.BranchId, x.ListingId, x.ListingVariantId },
                        principalTable: "WebListingVariants",
                        principalColumns: new[] { "BranchId", "ListingId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebProductImages_WebListings_BranchId_ListingId",
                        columns: x => new { x.BranchId, x.ListingId },
                        principalTable: "WebListings",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebProductImages_WebMedia_BranchId_MediaId",
                        columns: x => new { x.BranchId, x.MediaId },
                        principalTable: "WebMedia",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebMedia_BranchId_OwnerSessionId",
                table: "WebMedia",
                columns: new[] { "BranchId", "OwnerSessionId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebMedia_ObjectKey",
                table: "WebMedia",
                column: "ObjectKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebMedia_OwnerAccountId",
                table: "WebMedia",
                column: "OwnerAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_WebProductImages_BranchId_ListingId",
                table: "WebProductImages",
                columns: new[] { "BranchId", "ListingId" },
                unique: true,
                filter: "[IsCover] = 1 AND [ListingVariantId] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WebProductImages_BranchId_ListingId_ListingVariantId",
                table: "WebProductImages",
                columns: new[] { "BranchId", "ListingId", "ListingVariantId" },
                unique: true,
                filter: "[IsCover] = 1 AND [ListingVariantId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WebProductImages_BranchId_MediaId",
                table: "WebProductImages",
                columns: new[] { "BranchId", "MediaId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebProductImages_MediaId",
                table: "WebProductImages",
                column: "MediaId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WebCatalogImageContents");

            migrationBuilder.DropTable(
                name: "WebPaymentProofContents");

            migrationBuilder.DropTable(
                name: "WebProductImages");

            migrationBuilder.DropTable(
                name: "WebMedia");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_WebListingVariants_BranchId_ListingId_Id",
                table: "WebListingVariants");
        }
    }
}
