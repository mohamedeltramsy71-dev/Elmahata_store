using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EnableDamagedSaleReturns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_StockMovements_Location",
                table: "StockMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ProductUnits_Location",
                table: "ProductUnits");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockMovements_Location",
                table: "StockMovements",
                sql: "[Location] IN (1, 2) OR ([Location] = 3 AND [Type] = 4 AND [QuantityChange] > 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ProductUnits_Location",
                table: "ProductUnits",
                sql: "[Location] IN (1, 2) OR ([Location] = 3 AND [Status] = 4)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF EXISTS (SELECT 1 FROM [dbo].[StockMovements] WHERE [Location] = 3)
                    OR EXISTS (SELECT 1 FROM [dbo].[ProductUnits] WHERE [Location] = 3)
                    THROW 51043, 'The migration cannot be reversed while damaged-return history exists.', 1;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockMovements_Location",
                table: "StockMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ProductUnits_Location",
                table: "ProductUnits");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockMovements_Location",
                table: "StockMovements",
                sql: "[Location] BETWEEN 1 AND 2");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ProductUnits_Location",
                table: "ProductUnits",
                sql: "[Location] BETWEEN 1 AND 2");
        }
    }
}
