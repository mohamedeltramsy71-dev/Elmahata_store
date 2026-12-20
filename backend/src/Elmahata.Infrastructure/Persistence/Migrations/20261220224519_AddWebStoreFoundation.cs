using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWebStoreFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WebGuestSessions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    SessionHash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RevokedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebGuestSessions", x => x.Id);
                    table.UniqueConstraint("AK_WebGuestSessions_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.ForeignKey(
                        name: "FK_WebGuestSessions_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebRequestKeys",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    PrincipalKind = table.Column<byte>(type: "tinyint", nullable: false),
                    PrincipalKey = table.Column<long>(type: "bigint", nullable: false),
                    Operation = table.Column<string>(type: "varchar(60)", unicode: false, maxLength: 60, nullable: false, collation: "Latin1_General_100_BIN2"),
                    ClientKey = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false, collation: "Latin1_General_100_BIN2"),
                    RequestDigest = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false),
                    ResourceId = table.Column<long>(type: "bigint", nullable: true),
                    ResultCode = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebRequestKeys", x => x.Id);
                    table.UniqueConstraint("AK_WebRequestKeys_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.CheckConstraint("CK_WebRequestKeys_Identity", "[PrincipalKind] IN (1, 2) AND [PrincipalKey] > 0 AND (([ResourceId] IS NULL AND [ResultCode] IS NULL) OR ([ResourceId] IS NOT NULL AND [ResultCode] IS NOT NULL AND [ResourceId] > 0 AND [ResultCode] BETWEEN 200 AND 299))");
                    table.ForeignKey(
                        name: "FK_WebRequestKeys_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebStoreSettings",
                columns: table => new
                {
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    Enabled = table.Column<bool>(type: "bit", nullable: false),
                    HoldMinutes = table.Column<int>(type: "int", nullable: false, defaultValue: 1440),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebStoreSettings", x => x.BranchId);
                    table.CheckConstraint("CK_WebStoreSettings_Hold", "[HoldMinutes] > 0");
                    table.ForeignKey(
                        name: "FK_WebStoreSettings_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebDeliveryRoutes",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    GovernorateId = table.Column<int>(type: "int", nullable: false),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebDeliveryRoutes", x => x.Id);
                    table.UniqueConstraint("AK_WebDeliveryRoutes_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.ForeignKey(
                        name: "FK_WebDeliveryRoutes_Governorates_GovernorateId",
                        column: x => x.GovernorateId,
                        principalTable: "Governorates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebDeliveryRoutes_ShippingCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "ShippingCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebDeliveryRoutes_WebStoreSettings_BranchId",
                        column: x => x.BranchId,
                        principalTable: "WebStoreSettings",
                        principalColumn: "BranchId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebDeliveryRoutes_BranchId_GovernorateId",
                table: "WebDeliveryRoutes",
                columns: new[] { "BranchId", "GovernorateId" },
                unique: true,
                filter: "[IsActive] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_WebDeliveryRoutes_CompanyId",
                table: "WebDeliveryRoutes",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_WebDeliveryRoutes_GovernorateId",
                table: "WebDeliveryRoutes",
                column: "GovernorateId");

            migrationBuilder.CreateIndex(
                name: "IX_WebGuestSessions_SessionHash",
                table: "WebGuestSessions",
                column: "SessionHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebRequestKeys_BranchId_PrincipalKind_PrincipalKey_Operation_ClientKey",
                table: "WebRequestKeys",
                columns: new[] { "BranchId", "PrincipalKind", "PrincipalKey", "Operation", "ClientKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebStoreSettings_Enabled",
                table: "WebStoreSettings",
                column: "Enabled",
                unique: true,
                filter: "[Enabled] = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WebDeliveryRoutes");

            migrationBuilder.DropTable(
                name: "WebGuestSessions");

            migrationBuilder.DropTable(
                name: "WebRequestKeys");

            migrationBuilder.DropTable(
                name: "WebStoreSettings");
        }
    }
}
