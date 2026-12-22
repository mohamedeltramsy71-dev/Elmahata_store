using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWebOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WebOrders",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    PublicId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Number = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    AccountId = table.Column<int>(type: "int", nullable: true),
                    GuestSessionId = table.Column<long>(type: "bigint", nullable: true),
                    SubmitPrincipalKind = table.Column<byte>(type: "tinyint", nullable: false),
                    SubmitPrincipalKey = table.Column<long>(type: "bigint", nullable: false),
                    SubmitKey = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false, collation: "Latin1_General_100_BIN2"),
                    SubmittedQuoteId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    SubmittedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    HoldMinutesSnapshot = table.Column<int>(type: "int", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebOrders", x => x.Id);
                    table.UniqueConstraint("AK_WebOrders_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.CheckConstraint("CK_WebOrders_Hold", "[HoldMinutesSnapshot] > 0 AND [ExpiresAtUtc] > [SubmittedAtUtc]");
                    table.CheckConstraint("CK_WebOrders_Owner", "([AccountId] IS NOT NULL AND [GuestSessionId] IS NULL AND [SubmitPrincipalKind] = 1 AND [SubmitPrincipalKey] = [AccountId]) OR ([AccountId] IS NULL AND [GuestSessionId] IS NOT NULL AND [SubmitPrincipalKind] = 2 AND [SubmitPrincipalKey] = [GuestSessionId])");
                    table.ForeignKey(
                        name: "FK_WebOrders_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebOrders_CustomerAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "CustomerAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebOrders_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebOrders_WebGuestSessions_BranchId_GuestSessionId",
                        columns: x => new { x.BranchId, x.GuestSessionId },
                        principalTable: "WebGuestSessions",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebOrderAttempts",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    OrderId = table.Column<long>(type: "bigint", nullable: false),
                    AttemptNo = table.Column<int>(type: "int", nullable: false),
                    IsCurrent = table.Column<bool>(type: "bit", nullable: false),
                    WebOrderKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PriceDocumentId = table.Column<long>(type: "bigint", nullable: false),
                    AcceptedQuoteId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AcceptedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    QuoteFingerprint = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    GovernorateId = table.Column<int>(type: "int", nullable: false),
                    RateId = table.Column<long>(type: "bigint", nullable: false),
                    Snapshot = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebOrderAttempts", x => x.Id);
                    table.UniqueConstraint("AK_WebOrderAttempts_BranchId_Id", x => new { x.BranchId, x.Id });
                    table.ForeignKey(
                        name: "FK_WebOrderAttempts_PriceDocuments_PriceDocumentId",
                        column: x => x.PriceDocumentId,
                        principalTable: "PriceDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebOrderAttempts_ShippingRates_RateId",
                        column: x => x.RateId,
                        principalTable: "ShippingRates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebOrderAttempts_WebCheckoutQuotes_AcceptedQuoteId",
                        column: x => x.AcceptedQuoteId,
                        principalTable: "WebCheckoutQuotes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebOrderAttempts_WebOrders_BranchId_OrderId",
                        columns: x => new { x.BranchId, x.OrderId },
                        principalTable: "WebOrders",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebOrderEvents",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    OrderId = table.Column<long>(type: "bigint", nullable: false),
                    EventKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    FromStatus = table.Column<byte>(type: "tinyint", nullable: true),
                    ToStatus = table.Column<byte>(type: "tinyint", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ActorKind = table.Column<byte>(type: "tinyint", nullable: false),
                    AccountId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebOrderEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WebOrderEvents_WebOrders_BranchId_OrderId",
                        columns: x => new { x.BranchId, x.OrderId },
                        principalTable: "WebOrders",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebOrderLineSnapshots",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    AttemptId = table.Column<long>(type: "bigint", nullable: false),
                    PriceLineId = table.Column<long>(type: "bigint", nullable: false),
                    ListingVariantId = table.Column<long>(type: "bigint", nullable: false),
                    ProductName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    VariantLabel = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Sku = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    PolicySnapshot = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebOrderLineSnapshots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WebOrderLineSnapshots_PriceLines_PriceLineId",
                        column: x => x.PriceLineId,
                        principalTable: "PriceLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebOrderLineSnapshots_WebListingVariants_BranchId_ListingVariantId",
                        columns: x => new { x.BranchId, x.ListingVariantId },
                        principalTable: "WebListingVariants",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WebOrderLineSnapshots_WebOrderAttempts_BranchId_AttemptId",
                        columns: x => new { x.BranchId, x.AttemptId },
                        principalTable: "WebOrderAttempts",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebOrderAttempts_AcceptedQuoteId",
                table: "WebOrderAttempts",
                column: "AcceptedQuoteId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebOrderAttempts_BranchId_OrderId",
                table: "WebOrderAttempts",
                columns: new[] { "BranchId", "OrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebOrderAttempts_OrderId",
                table: "WebOrderAttempts",
                column: "OrderId",
                unique: true,
                filter: "[IsCurrent] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_WebOrderAttempts_OrderId_AttemptNo",
                table: "WebOrderAttempts",
                columns: new[] { "OrderId", "AttemptNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebOrderAttempts_PriceDocumentId",
                table: "WebOrderAttempts",
                column: "PriceDocumentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebOrderAttempts_RateId",
                table: "WebOrderAttempts",
                column: "RateId");

            migrationBuilder.CreateIndex(
                name: "IX_WebOrderAttempts_WebOrderKey",
                table: "WebOrderAttempts",
                column: "WebOrderKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebOrderEvents_BranchId_OrderId",
                table: "WebOrderEvents",
                columns: new[] { "BranchId", "OrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebOrderEvents_OrderId_EventKey",
                table: "WebOrderEvents",
                columns: new[] { "OrderId", "EventKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebOrderLineSnapshots_BranchId_AttemptId",
                table: "WebOrderLineSnapshots",
                columns: new[] { "BranchId", "AttemptId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebOrderLineSnapshots_BranchId_ListingVariantId",
                table: "WebOrderLineSnapshots",
                columns: new[] { "BranchId", "ListingVariantId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebOrderLineSnapshots_PriceLineId",
                table: "WebOrderLineSnapshots",
                column: "PriceLineId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebOrders_AccountId",
                table: "WebOrders",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_WebOrders_BranchId_GuestSessionId",
                table: "WebOrders",
                columns: new[] { "BranchId", "GuestSessionId" });

            migrationBuilder.CreateIndex(
                name: "IX_WebOrders_BranchId_Number",
                table: "WebOrders",
                columns: new[] { "BranchId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebOrders_BranchId_SubmitPrincipalKind_SubmitPrincipalKey_SubmitKey",
                table: "WebOrders",
                columns: new[] { "BranchId", "SubmitPrincipalKind", "SubmitPrincipalKey", "SubmitKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebOrders_CustomerId",
                table: "WebOrders",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_WebOrders_PublicId",
                table: "WebOrders",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebOrders_Status_ExpiresAtUtc",
                table: "WebOrders",
                columns: new[] { "Status", "ExpiresAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WebOrderEvents");

            migrationBuilder.DropTable(
                name: "WebOrderLineSnapshots");

            migrationBuilder.DropTable(
                name: "WebOrderAttempts");

            migrationBuilder.DropTable(
                name: "WebOrders");
        }
    }
}
