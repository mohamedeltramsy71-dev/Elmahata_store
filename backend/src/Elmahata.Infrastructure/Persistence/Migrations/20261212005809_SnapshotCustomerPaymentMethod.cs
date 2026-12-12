using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SnapshotCustomerPaymentMethod : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte>(
                name: "PaymentMethodKindSnapshot",
                table: "CustomerPayments",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)0);

            migrationBuilder.AddColumn<string>(
                name: "PaymentMethodNameSnapshot",
                table: "CustomerPayments",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql(
                """
                UPDATE receipt
                SET [PaymentMethodKindSnapshot] = method.[Kind],
                    [PaymentMethodNameSnapshot] = method.[Name]
                FROM [dbo].[CustomerPayments] AS receipt
                INNER JOIN [dbo].[PaymentMethods] AS method ON method.[Id] = receipt.[PaymentMethodId];
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_CustomerPayments_MethodSnapshot",
                table: "CustomerPayments",
                sql: "[PaymentMethodKindSnapshot] BETWEEN 1 AND 3 AND LEN([PaymentMethodNameSnapshot]) > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CustomerPayments_MethodSnapshot",
                table: "CustomerPayments");

            migrationBuilder.DropColumn(
                name: "PaymentMethodKindSnapshot",
                table: "CustomerPayments");

            migrationBuilder.DropColumn(
                name: "PaymentMethodNameSnapshot",
                table: "CustomerPayments");
        }
    }
}
