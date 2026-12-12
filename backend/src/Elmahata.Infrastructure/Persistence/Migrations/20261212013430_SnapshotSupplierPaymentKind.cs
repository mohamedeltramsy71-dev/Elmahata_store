using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SnapshotSupplierPaymentKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte>(
                name: "PaymentMethodKindSnapshot",
                table: "SupplierPayments",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)0);

            migrationBuilder.Sql(
                """
                UPDATE payment
                SET [PaymentMethodKindSnapshot] = method.[Kind]
                FROM [dbo].[SupplierPayments] AS payment
                INNER JOIN [dbo].[PaymentMethods] AS method ON method.[Id] = payment.[PaymentMethodId];
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_SupplierPayments_MethodKindSnapshot",
                table: "SupplierPayments",
                sql: "[PaymentMethodKindSnapshot] BETWEEN 1 AND 3");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SupplierPayments_MethodKindSnapshot",
                table: "SupplierPayments");

            migrationBuilder.DropColumn(
                name: "PaymentMethodKindSnapshot",
                table: "SupplierPayments");
        }
    }
}
