using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWebCustomerAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AccessExpiresAtUtc",
                table: "RefreshTokens",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AccessTokenHash",
                table: "RefreshTokens",
                type: "varchar(200)",
                unicode: false,
                maxLength: 200,
                nullable: true,
                collation: "Latin1_General_100_BIN2");

            migrationBuilder.CreateTable(
                name: "CustomerSignups",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Phone = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    EmailProofHash = table.Column<string>(type: "varchar(200)", unicode: false, maxLength: 200, nullable: false, collation: "Latin1_General_100_BIN2"),
                    PhoneProofHash = table.Column<string>(type: "varchar(200)", unicode: false, maxLength: 200, nullable: false, collation: "Latin1_General_100_BIN2"),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UsedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerSignups", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "WebAddresses",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AccountId = table.Column<int>(type: "int", nullable: false),
                    Label = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    RecipientName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Phone = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    WhatsApp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    GovernorateId = table.Column<int>(type: "int", nullable: false),
                    City = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Address = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    PostalCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    IsDefault = table.Column<bool>(type: "bit", nullable: false),
                    DisabledAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebAddresses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WebAddresses_CustomerAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "CustomerAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebAddresses_Governorates_GovernorateId",
                        column: x => x.GovernorateId,
                        principalTable: "Governorates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_AccessTokenHash",
                table: "RefreshTokens",
                column: "AccessTokenHash",
                unique: true,
                filter: "[AccessTokenHash] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerPasswordResets_TokenHash",
                table: "CustomerPasswordResets",
                column: "TokenHash");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerSignups_Email_ExpiresAtUtc",
                table: "CustomerSignups",
                columns: new[] { "Email", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerSignups_EmailProofHash",
                table: "CustomerSignups",
                column: "EmailProofHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CustomerSignups_Phone_ExpiresAtUtc",
                table: "CustomerSignups",
                columns: new[] { "Phone", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_WebAddresses_AccountId",
                table: "WebAddresses",
                column: "AccountId",
                unique: true,
                filter: "[IsDefault] = 1 AND [DisabledAtUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WebAddresses_GovernorateId",
                table: "WebAddresses",
                column: "GovernorateId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CustomerSignups");

            migrationBuilder.DropTable(
                name: "WebAddresses");

            migrationBuilder.DropIndex(
                name: "IX_RefreshTokens_AccessTokenHash",
                table: "RefreshTokens");

            migrationBuilder.DropIndex(
                name: "IX_CustomerPasswordResets_TokenHash",
                table: "CustomerPasswordResets");

            migrationBuilder.DropColumn(
                name: "AccessExpiresAtUtc",
                table: "RefreshTokens");

            migrationBuilder.DropColumn(
                name: "AccessTokenHash",
                table: "RefreshTokens");
        }
    }
}
