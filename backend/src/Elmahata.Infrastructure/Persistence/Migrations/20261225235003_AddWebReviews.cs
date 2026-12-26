using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWebReviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WebGuestGrants",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    OrderId = table.Column<long>(type: "bigint", nullable: false),
                    Purpose = table.Column<byte>(type: "tinyint", nullable: false),
                    TokenHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RevokedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebGuestGrants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WebGuestGrants_WebOrders_BranchId_OrderId",
                        columns: x => new { x.BranchId, x.OrderId },
                        principalTable: "WebOrders",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebPhoneChallenges",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    OrderId = table.Column<long>(type: "bigint", nullable: false),
                    ProtectedCode = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ClosedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Attempts = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebPhoneChallenges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WebPhoneChallenges_WebOrders_BranchId_OrderId",
                        columns: x => new { x.BranchId, x.OrderId },
                        principalTable: "WebOrders",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebReviews",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    OrderId = table.Column<long>(type: "bigint", nullable: false),
                    ProductId = table.Column<int>(type: "int", nullable: true),
                    Stars = table.Column<int>(type: "int", nullable: false),
                    ServiceStars = table.Column<int>(type: "int", nullable: true),
                    DeliveryStars = table.Column<int>(type: "int", nullable: true),
                    Comment = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    HiddenAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    HiddenById = table.Column<int>(type: "int", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebReviews", x => x.Id);
                    table.CheckConstraint("CK_WebReviews_Ratings", "[Stars] BETWEEN 1 AND 5 AND ([ServiceStars] IS NULL OR [ServiceStars] BETWEEN 1 AND 5) AND ([DeliveryStars] IS NULL OR [DeliveryStars] BETWEEN 1 AND 5) AND ([ProductId] IS NULL OR ([ServiceStars] IS NULL AND [DeliveryStars] IS NULL))");
                    table.ForeignKey(
                        name: "FK_WebReviews_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebReviews_Users_HiddenById",
                        column: x => x.HiddenById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebReviews_WebOrders_BranchId_OrderId",
                        columns: x => new { x.BranchId, x.OrderId },
                        principalTable: "WebOrders",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebGuestGrants_BranchId_OrderId_Purpose",
                table: "WebGuestGrants",
                columns: new[] { "BranchId", "OrderId", "Purpose" });

            migrationBuilder.CreateIndex(
                name: "IX_WebGuestGrants_TokenHash",
                table: "WebGuestGrants",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebPhoneChallenges_BranchId_OrderId_CreatedAtUtc",
                table: "WebPhoneChallenges",
                columns: new[] { "BranchId", "OrderId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_WebReviews_BranchId_OrderId",
                table: "WebReviews",
                columns: new[] { "BranchId", "OrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebReviews_BranchId_ProductId_HiddenAtUtc_Id",
                table: "WebReviews",
                columns: new[] { "BranchId", "ProductId", "HiddenAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_WebReviews_HiddenById",
                table: "WebReviews",
                column: "HiddenById");

            migrationBuilder.CreateIndex(
                name: "IX_WebReviews_OrderId",
                table: "WebReviews",
                column: "OrderId",
                unique: true,
                filter: "[ProductId] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WebReviews_OrderId_ProductId",
                table: "WebReviews",
                columns: new[] { "OrderId", "ProductId" },
                unique: true,
                filter: "[ProductId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WebReviews_ProductId",
                table: "WebReviews",
                column: "ProductId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WebGuestGrants");

            migrationBuilder.DropTable(
                name: "WebPhoneChallenges");

            migrationBuilder.DropTable(
                name: "WebReviews");
        }
    }
}
