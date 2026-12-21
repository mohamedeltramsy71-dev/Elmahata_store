using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWebCatalogFeaturedRank : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FeaturedRank",
                table: "WebListings",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FeaturedRank",
                table: "WebListings");
        }
    }
}
