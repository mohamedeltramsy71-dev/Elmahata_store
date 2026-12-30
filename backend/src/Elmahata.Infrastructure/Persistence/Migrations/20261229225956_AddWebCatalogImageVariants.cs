using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWebCatalogImageVariants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WebCatalogImageVariants",
                columns: table => new
                {
                    MediaId = table.Column<long>(type: "bigint", nullable: false),
                    Width = table.Column<int>(type: "int", nullable: false),
                    Height = table.Column<int>(type: "int", nullable: false),
                    ObjectKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Bytes = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebCatalogImageVariants", x => new { x.MediaId, x.Width });
                    table.CheckConstraint("CK_WebCatalogImageVariants_Bytes", "DATALENGTH([Bytes]) BETWEEN 1 AND 5242880");
                    table.CheckConstraint("CK_WebCatalogImageVariants_Height", "[Height] BETWEEN 1 AND 4096");
                    table.CheckConstraint("CK_WebCatalogImageVariants_Width", "[Width] IN (320, 640, 1280)");
                    table.ForeignKey(
                        name: "FK_WebCatalogImageVariants_WebCatalogImageContents_MediaId",
                        column: x => x.MediaId,
                        principalTable: "WebCatalogImageContents",
                        principalColumn: "MediaId",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WebCatalogImageVariants");
        }
    }
}
