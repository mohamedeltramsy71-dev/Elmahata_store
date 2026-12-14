using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddShippingSettlementSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_MoneyTransactions_Kind",
                table: "MoneyTransactions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MoneyTransactions_Reversal",
                table: "MoneyTransactions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CustomerEntries_Source",
                table: "CustomerEntries");

            migrationBuilder.AddColumn<long>(
                name: "ShippingEffectId",
                table: "CustomerEntries",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_PriceDocuments_Id_BranchId",
                table: "PriceDocuments",
                columns: new[] { "Id", "BranchId" });

            migrationBuilder.CreateTable(
                name: "Governorates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    NameAr = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Governorates", x => x.Id);
                    table.CheckConstraint("CK_Governorates_Name", "LEN([Code]) > 0 AND LEN([NameAr]) > 0");
                });

            migrationBuilder.CreateTable(
                name: "ShippingCompanies",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    NormalizedName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    Phone = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    ContactName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedById = table.Column<int>(type: "int", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedById = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShippingCompanies", x => x.Id);
                    table.CheckConstraint("CK_ShippingCompanies_Name", "LEN([Name]) > 0 AND LEN([NormalizedName]) > 0");
                });

            migrationBuilder.CreateTable(
                name: "CarrierBranchBalances",
                columns: table => new
                {
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    Balance = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarrierBranchBalances", x => new { x.CompanyId, x.BranchId });
                    table.ForeignKey(
                        name: "FK_CarrierBranchBalances_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CarrierBranchBalances_ShippingCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "ShippingCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ShippingRates",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    GovernorateId = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    EffectiveFromUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EffectiveToUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedById = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShippingRates", x => x.Id);
                    table.UniqueConstraint("AK_ShippingRates_Id_CompanyId_GovernorateId", x => new { x.Id, x.CompanyId, x.GovernorateId });
                    table.CheckConstraint("CK_ShippingRates_AmountPeriod", "[Amount] >= 0 AND ([EffectiveToUtc] IS NULL OR [EffectiveToUtc] > [EffectiveFromUtc])");
                    table.ForeignKey(
                        name: "FK_ShippingRates_Governorates_GovernorateId",
                        column: x => x.GovernorateId,
                        principalTable: "Governorates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShippingRates_ShippingCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "ShippingCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShippingRates_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CarrierSettlements",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    Number = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    PostedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PostedById = table.Column<int>(type: "int", nullable: false),
                    NetAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ClientSettlementKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MoneyTransactionId = table.Column<long>(type: "bigint", nullable: true),
                    ReversalOfId = table.Column<long>(type: "bigint", nullable: true),
                    ExternalReference = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarrierSettlements", x => x.Id);
                    table.UniqueConstraint("AK_CarrierSettlements_Id_BranchId_CompanyId", x => new { x.Id, x.BranchId, x.CompanyId });
                    table.CheckConstraint("CK_CarrierSettlements_Document", "LEN([Number]) > 0 AND [ClientSettlementKey] <> '00000000-0000-0000-0000-000000000000'\nAND ([ReversalOfId] IS NULL OR ([ReversalOfId] <> [Id] AND [Reason] IS NOT NULL AND LEN([Reason]) > 0))");
                    table.CheckConstraint("CK_CarrierSettlements_Money", "([NetAmount] = 0 AND [MoneyTransactionId] IS NULL) OR ([NetAmount] <> 0 AND [MoneyTransactionId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_CarrierSettlements_CarrierBranchBalances_CompanyId_BranchId",
                        columns: x => new { x.CompanyId, x.BranchId },
                        principalTable: "CarrierBranchBalances",
                        principalColumns: new[] { "CompanyId", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CarrierSettlements_CarrierSettlements_ReversalOfId_BranchId_CompanyId",
                        columns: x => new { x.ReversalOfId, x.BranchId, x.CompanyId },
                        principalTable: "CarrierSettlements",
                        principalColumns: new[] { "Id", "BranchId", "CompanyId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CarrierSettlements_MoneyTransactions_BranchId_MoneyTransactionId",
                        columns: x => new { x.BranchId, x.MoneyTransactionId },
                        principalTable: "MoneyTransactions",
                        principalColumns: new[] { "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CarrierSettlements_Users_PostedById",
                        column: x => x.PostedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ShippingOrders",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    Number = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    SourceKind = table.Column<byte>(type: "tinyint", nullable: false),
                    SaleInvoiceId = table.Column<long>(type: "bigint", nullable: true),
                    WebOrderKey = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PriceDocumentId = table.Column<long>(type: "bigint", nullable: true),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    RateId = table.Column<long>(type: "bigint", nullable: false),
                    GovernorateId = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedById = table.Column<int>(type: "int", nullable: false),
                    CompanyNameSnapshot = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    GovernorateSnapshot = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    City = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Address = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    PostalCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    RecipientName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    RecipientPhone = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    GoodsNet = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    DeliveryFee = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Total = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PaidAtDispatch = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CreditOffset = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CodExpected = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    TrackingNo = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    DispatchedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeliveredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RefusedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReturnedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CodCollected = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    LastEventAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShippingOrders", x => x.Id);
                    table.UniqueConstraint("AK_ShippingOrders_Id_BranchId", x => new { x.Id, x.BranchId });
                    table.UniqueConstraint("AK_ShippingOrders_Id_BranchId_CompanyId", x => new { x.Id, x.BranchId, x.CompanyId });
                    table.UniqueConstraint("AK_ShippingOrders_Id_BranchId_CustomerId", x => new { x.Id, x.BranchId, x.CustomerId });
                    table.CheckConstraint("CK_ShippingOrders_Amounts", "[GoodsNet] >= 0 AND [DeliveryFee] >= 0 AND [PaidAtDispatch] >= 0 AND [CreditOffset] >= 0\nAND [Total] = [GoodsNet] + [DeliveryFee] AND [CodExpected] >= 0\nAND [CodExpected] = [Total] - [PaidAtDispatch] - [CreditOffset]");
                    table.CheckConstraint("CK_ShippingOrders_Receipt", "LEN([Number]) > 0 AND LEN([RecipientName]) > 0 AND LEN([RecipientPhone]) > 0\nAND LEN([Address]) > 0 AND LEN([City]) > 0 AND LEN([GovernorateSnapshot]) > 0\nAND LEN([CompanyNameSnapshot]) > 0 AND ([TrackingNo] IS NULL OR LEN([TrackingNo]) > 0)");
                    table.CheckConstraint("CK_ShippingOrders_Source", "([SourceKind] = 1 AND [SaleInvoiceId] IS NOT NULL AND [WebOrderKey] IS NULL AND [PriceDocumentId] IS NULL)\nOR ([SourceKind] = 2 AND [SaleInvoiceId] IS NULL AND [WebOrderKey] IS NOT NULL\n    AND [WebOrderKey] <> '00000000-0000-0000-0000-000000000000' AND [PriceDocumentId] IS NOT NULL)");
                    table.CheckConstraint("CK_ShippingOrders_Status", "[Status] BETWEEN 1 AND 7\nAND (([Status] = 3 AND [DeliveredAtUtc] IS NOT NULL AND [CodCollected] IS NOT NULL\n        AND [CodCollected] = [CodExpected])\n    OR ([Status] <> 3 AND [DeliveredAtUtc] IS NULL AND [CodCollected] IS NULL))");
                    table.ForeignKey(
                        name: "FK_ShippingOrders_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShippingOrders_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShippingOrders_PriceDocuments_PriceDocumentId_BranchId",
                        columns: x => new { x.PriceDocumentId, x.BranchId },
                        principalTable: "PriceDocuments",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShippingOrders_SaleInvoices_SaleInvoiceId_BranchId",
                        columns: x => new { x.SaleInvoiceId, x.BranchId },
                        principalTable: "SaleInvoices",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShippingOrders_ShippingRates_RateId_CompanyId_GovernorateId",
                        columns: x => new { x.RateId, x.CompanyId, x.GovernorateId },
                        principalTable: "ShippingRates",
                        principalColumns: new[] { "Id", "CompanyId", "GovernorateId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShippingOrders_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CarrierAllocations",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    SettlementId = table.Column<long>(type: "bigint", nullable: false),
                    ShippingOrderId = table.Column<long>(type: "bigint", nullable: false),
                    AppliedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    OriginalAllocationId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarrierAllocations", x => x.Id);
                    table.UniqueConstraint("AK_CarrierAllocations_Id_ShippingOrderId", x => new { x.Id, x.ShippingOrderId });
                    table.CheckConstraint("CK_CarrierAllocations_Amount", "[AppliedAmount] <> 0 AND ([OriginalAllocationId] IS NULL OR [OriginalAllocationId] <> [Id])");
                    table.ForeignKey(
                        name: "FK_CarrierAllocations_CarrierAllocations_OriginalAllocationId_ShippingOrderId",
                        columns: x => new { x.OriginalAllocationId, x.ShippingOrderId },
                        principalTable: "CarrierAllocations",
                        principalColumns: new[] { "Id", "ShippingOrderId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CarrierAllocations_CarrierSettlements_SettlementId_BranchId_CompanyId",
                        columns: x => new { x.SettlementId, x.BranchId, x.CompanyId },
                        principalTable: "CarrierSettlements",
                        principalColumns: new[] { "Id", "BranchId", "CompanyId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CarrierAllocations_ShippingOrders_ShippingOrderId_BranchId_CompanyId",
                        columns: x => new { x.ShippingOrderId, x.BranchId, x.CompanyId },
                        principalTable: "ShippingOrders",
                        principalColumns: new[] { "Id", "BranchId", "CompanyId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ShippingEvents",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    ShippingOrderId = table.Column<long>(type: "bigint", nullable: false),
                    EventType = table.Column<byte>(type: "tinyint", nullable: false),
                    FromStatus = table.Column<byte>(type: "tinyint", nullable: false),
                    ToStatus = table.Column<byte>(type: "tinyint", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ActorId = table.Column<int>(type: "int", nullable: false),
                    EventKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ExternalReference = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShippingEvents", x => x.Id);
                    table.UniqueConstraint("AK_ShippingEvents_Id_ShippingOrderId_BranchId", x => new { x.Id, x.ShippingOrderId, x.BranchId });
                    table.CheckConstraint("CK_ShippingEvents_Transition", "LEN([EventKey]) > 0 AND\n(([EventType] = 1 AND [FromStatus] = 0 AND [ToStatus] = 1)\n OR ([EventType] = 2 AND [FromStatus] = 1 AND [ToStatus] = 2)\n OR ([EventType] = 3 AND [FromStatus] = 1 AND [ToStatus] = 7)\n OR ([EventType] = 4 AND [FromStatus] = 2 AND [ToStatus] = 3)\n OR ([EventType] = 5 AND [FromStatus] = 2 AND [ToStatus] = 4)\n OR ([EventType] = 6 AND [FromStatus] = 4 AND [ToStatus] = 5)\n OR ([EventType] = 7 AND [FromStatus] = 5 AND [ToStatus] = 6)\n OR ([EventType] = 8 AND [FromStatus] = 2 AND [ToStatus] = 2)\n OR ([EventType] = 9 AND [FromStatus] IN (4, 5) AND [FromStatus] = [ToStatus]))");
                    table.ForeignKey(
                        name: "FK_ShippingEvents_ShippingOrders_ShippingOrderId_BranchId",
                        columns: x => new { x.ShippingOrderId, x.BranchId },
                        principalTable: "ShippingOrders",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShippingEvents_Users_ActorId",
                        column: x => x.ActorId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CarrierEntries",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    ShippingOrderId = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<byte>(type: "tinyint", nullable: false),
                    SignedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    BalanceAfter = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ShippingEventId = table.Column<long>(type: "bigint", nullable: true),
                    AllocationId = table.Column<long>(type: "bigint", nullable: true),
                    ReversalOfId = table.Column<long>(type: "bigint", nullable: true),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ActorId = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarrierEntries", x => x.Id);
                    table.UniqueConstraint("AK_CarrierEntries_Id_ShippingOrderId", x => new { x.Id, x.ShippingOrderId });
                    table.CheckConstraint("CK_CarrierEntries_Source", "(([Kind] = 1 AND [SignedAmount] > 0 OR [Kind] IN (2, 3) AND [SignedAmount] < 0)\n    AND [ShippingEventId] IS NOT NULL AND [AllocationId] IS NULL AND [ReversalOfId] IS NULL)\nOR ([Kind] IN (4, 5) AND [SignedAmount] <> 0 AND [ShippingEventId] IS NULL AND [AllocationId] IS NOT NULL\n    AND (([Kind] = 4 AND [ReversalOfId] IS NULL)\n        OR ([Kind] = 5 AND [ReversalOfId] IS NOT NULL AND [ReversalOfId] <> [Id])))");
                    table.ForeignKey(
                        name: "FK_CarrierEntries_CarrierAllocations_AllocationId_ShippingOrderId",
                        columns: x => new { x.AllocationId, x.ShippingOrderId },
                        principalTable: "CarrierAllocations",
                        principalColumns: new[] { "Id", "ShippingOrderId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CarrierEntries_CarrierBranchBalances_CompanyId_BranchId",
                        columns: x => new { x.CompanyId, x.BranchId },
                        principalTable: "CarrierBranchBalances",
                        principalColumns: new[] { "CompanyId", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CarrierEntries_CarrierEntries_ReversalOfId_ShippingOrderId",
                        columns: x => new { x.ReversalOfId, x.ShippingOrderId },
                        principalTable: "CarrierEntries",
                        principalColumns: new[] { "Id", "ShippingOrderId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CarrierEntries_ShippingEvents_ShippingEventId_ShippingOrderId_BranchId",
                        columns: x => new { x.ShippingEventId, x.ShippingOrderId, x.BranchId },
                        principalTable: "ShippingEvents",
                        principalColumns: new[] { "Id", "ShippingOrderId", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CarrierEntries_ShippingOrders_ShippingOrderId_BranchId_CompanyId",
                        columns: x => new { x.ShippingOrderId, x.BranchId, x.CompanyId },
                        principalTable: "ShippingOrders",
                        principalColumns: new[] { "Id", "BranchId", "CompanyId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CarrierEntries_Users_ActorId",
                        column: x => x.ActorId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ShipmentReturns",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    ShippingOrderId = table.Column<long>(type: "bigint", nullable: false),
                    RefusalEventId = table.Column<long>(type: "bigint", nullable: false),
                    OutboundActual = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    ReturnActual = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    CostsConfirmedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LossBearer = table.Column<byte>(type: "tinyint", nullable: true),
                    DecidedById = table.Column<int>(type: "int", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ReceivedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReceivedById = table.Column<int>(type: "int", nullable: true),
                    SaleReturnId = table.Column<long>(type: "bigint", nullable: true),
                    WebCorrectionKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShipmentReturns", x => x.Id);
                    table.UniqueConstraint("AK_ShipmentReturns_Id_BranchId", x => new { x.Id, x.BranchId });
                    table.CheckConstraint("CK_ShipmentReturns_Correction", "LEN([Reason]) > 0 AND ([WebCorrectionKey] IS NULL OR LEN([WebCorrectionKey]) > 0)\nAND (([SaleReturnId] IS NULL AND [WebCorrectionKey] IS NULL)\n    OR (([SaleReturnId] IS NULL OR [WebCorrectionKey] IS NULL)\n    AND [ReceivedAtUtc] IS NOT NULL AND [CostsConfirmedAtUtc] IS NOT NULL AND [LossBearer] IS NOT NULL))");
                    table.CheckConstraint("CK_ShipmentReturns_Costs", "([OutboundActual] IS NULL OR [OutboundActual] >= 0) AND ([ReturnActual] IS NULL OR [ReturnActual] >= 0)\nAND ([CostsConfirmedAtUtc] IS NULL OR ([OutboundActual] IS NOT NULL AND [ReturnActual] IS NOT NULL\n    AND [OutboundActual] + [ReturnActual] <= 9999999999999999.99))");
                    table.CheckConstraint("CK_ShipmentReturns_Decision", "(([LossBearer] IS NULL AND [DecidedById] IS NULL)\n OR ([LossBearer] IS NOT NULL AND [LossBearer] IN (1, 2) AND [DecidedById] IS NOT NULL))\nAND (([ReceivedAtUtc] IS NULL AND [ReceivedById] IS NULL)\n  OR ([ReceivedAtUtc] IS NOT NULL AND [ReceivedById] IS NOT NULL))");
                    table.ForeignKey(
                        name: "FK_ShipmentReturns_SaleReturns_SaleReturnId_BranchId",
                        columns: x => new { x.SaleReturnId, x.BranchId },
                        principalTable: "SaleReturns",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShipmentReturns_ShippingEvents_RefusalEventId_ShippingOrderId_BranchId",
                        columns: x => new { x.RefusalEventId, x.ShippingOrderId, x.BranchId },
                        principalTable: "ShippingEvents",
                        principalColumns: new[] { "Id", "ShippingOrderId", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShipmentReturns_ShippingOrders_ShippingOrderId_BranchId",
                        columns: x => new { x.ShippingOrderId, x.BranchId },
                        principalTable: "ShippingOrders",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShipmentReturns_Users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShipmentReturns_Users_ReceivedById",
                        column: x => x.ReceivedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ShippingCustomerEffects",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    ShippingOrderId = table.Column<long>(type: "bigint", nullable: false),
                    EventId = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<byte>(type: "tinyint", nullable: false),
                    SignedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedById = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShippingCustomerEffects", x => x.Id);
                    table.UniqueConstraint("AK_ShippingCustomerEffects_Id_CustomerId_BranchId", x => new { x.Id, x.CustomerId, x.BranchId });
                    table.CheckConstraint("CK_ShippingCustomerEffects_Kind", "([Kind] = 1 AND [SignedAmount] < 0) OR ([Kind] IN (2, 3) AND [SignedAmount] > 0)");
                    table.ForeignKey(
                        name: "FK_ShippingCustomerEffects_ShippingEvents_EventId_ShippingOrderId_BranchId",
                        columns: x => new { x.EventId, x.ShippingOrderId, x.BranchId },
                        principalTable: "ShippingEvents",
                        principalColumns: new[] { "Id", "ShippingOrderId", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShippingCustomerEffects_ShippingOrders_ShippingOrderId_BranchId_CustomerId",
                        columns: x => new { x.ShippingOrderId, x.BranchId, x.CustomerId },
                        principalTable: "ShippingOrders",
                        principalColumns: new[] { "Id", "BranchId", "CustomerId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShippingCustomerEffects_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ShipmentReturnLines",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    ReturnId = table.Column<long>(type: "bigint", nullable: false),
                    SourceLineNo = table.Column<int>(type: "int", nullable: false),
                    SaleInvoiceLineId = table.Column<long>(type: "bigint", nullable: true),
                    PriceLineId = table.Column<long>(type: "bigint", nullable: true),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    Disposition = table.Column<int>(type: "int", nullable: false),
                    SaleReturnLineId = table.Column<long>(type: "bigint", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShipmentReturnLines", x => x.Id);
                    table.CheckConstraint("CK_ShipmentReturnLines_Source", "[SourceLineNo] > 0 AND [Quantity] > 0 AND [Disposition] IN (1, 2)\nAND (([SaleInvoiceLineId] IS NOT NULL AND [PriceLineId] IS NULL)\n    OR ([SaleInvoiceLineId] IS NULL AND [PriceLineId] IS NOT NULL AND [SaleReturnLineId] IS NULL))");
                    table.ForeignKey(
                        name: "FK_ShipmentReturnLines_PriceLines_PriceLineId",
                        column: x => x.PriceLineId,
                        principalTable: "PriceLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShipmentReturnLines_SaleInvoiceLines_SaleInvoiceLineId",
                        column: x => x.SaleInvoiceLineId,
                        principalTable: "SaleInvoiceLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShipmentReturnLines_SaleReturnLines_SaleReturnLineId_SaleInvoiceLineId",
                        columns: x => new { x.SaleReturnLineId, x.SaleInvoiceLineId },
                        principalTable: "SaleReturnLines",
                        principalColumns: new[] { "Id", "OriginalSaleLineId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShipmentReturnLines_ShipmentReturns_ReturnId_BranchId",
                        columns: x => new { x.ReturnId, x.BranchId },
                        principalTable: "ShipmentReturns",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_MoneyTransactions_Kind",
                table: "MoneyTransactions",
                sql: "[Kind] BETWEEN 1 AND 13");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MoneyTransactions_Reversal",
                table: "MoneyTransactions",
                sql: "[ReversalOfId] IS NULL OR ([ReversalOfId] <> [Id] AND [Kind] IN (5, 6, 11, 13))");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerEntries_ShippingEffectId",
                table: "CustomerEntries",
                column: "ShippingEffectId",
                unique: true,
                filter: "[ShippingEffectId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerEntries_ShippingEffectId_CustomerId_BranchId",
                table: "CustomerEntries",
                columns: new[] { "ShippingEffectId", "CustomerId", "BranchId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_CustomerEntries_Source",
                table: "CustomerEntries",
                sql: "([ShippingEffectId] IS NULL AND (\n    ([Kind] = 1 AND [SignedAmount] > 0 AND [SaleInvoiceId] IS NOT NULL\n        AND [SaleReturnId] IS NULL AND [PaymentId] IS NULL AND [CancellationId] IS NULL AND [ReversalOfEntryId] IS NULL)\n    OR ([Kind] = 3 AND [SignedAmount] < 0 AND [SaleReturnId] IS NOT NULL\n        AND [SaleInvoiceId] IS NULL AND [PaymentId] IS NULL AND [CancellationId] IS NULL AND [ReversalOfEntryId] IS NULL)\n    OR (([Kind] = 2 AND [SignedAmount] < 0 OR [Kind] = 4 AND [SignedAmount] > 0)\n        AND [PaymentId] IS NOT NULL AND [SaleInvoiceId] IS NULL AND [SaleReturnId] IS NULL\n        AND [CancellationId] IS NULL AND [ReversalOfEntryId] IS NULL)\n    OR ([Kind] = 5 AND [SignedAmount] <> 0 AND [ReversalOfEntryId] IS NOT NULL\n        AND [ReversalOfEntryId] <> [Id] AND [SaleInvoiceId] IS NULL AND [SaleReturnId] IS NULL\n        AND (([PaymentId] IS NULL AND [CancellationId] IS NOT NULL)\n          OR ([PaymentId] IS NOT NULL AND [CancellationId] IS NULL)))\n))\nOR ([ShippingEffectId] IS NOT NULL AND [SaleInvoiceId] IS NULL AND [SaleReturnId] IS NULL\n    AND [PaymentId] IS NULL AND [CancellationId] IS NULL AND [ReversalOfEntryId] IS NULL\n    AND (([Kind] = 6 AND [SignedAmount] < 0) OR ([Kind] IN (7, 8) AND [SignedAmount] > 0)))");

            migrationBuilder.CreateIndex(
                name: "IX_CarrierAllocations_OriginalAllocationId",
                table: "CarrierAllocations",
                column: "OriginalAllocationId",
                unique: true,
                filter: "[OriginalAllocationId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CarrierAllocations_OriginalAllocationId_ShippingOrderId",
                table: "CarrierAllocations",
                columns: new[] { "OriginalAllocationId", "ShippingOrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_CarrierAllocations_SettlementId_BranchId_CompanyId",
                table: "CarrierAllocations",
                columns: new[] { "SettlementId", "BranchId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_CarrierAllocations_SettlementId_ShippingOrderId",
                table: "CarrierAllocations",
                columns: new[] { "SettlementId", "ShippingOrderId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CarrierAllocations_ShippingOrderId_BranchId_CompanyId",
                table: "CarrierAllocations",
                columns: new[] { "ShippingOrderId", "BranchId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_CarrierBranchBalances_BranchId",
                table: "CarrierBranchBalances",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_CarrierEntries_ActorId",
                table: "CarrierEntries",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_CarrierEntries_AllocationId",
                table: "CarrierEntries",
                column: "AllocationId",
                unique: true,
                filter: "[AllocationId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CarrierEntries_AllocationId_ShippingOrderId",
                table: "CarrierEntries",
                columns: new[] { "AllocationId", "ShippingOrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_CarrierEntries_BranchId_CompanyId_OccurredAtUtc_Id",
                table: "CarrierEntries",
                columns: new[] { "BranchId", "CompanyId", "OccurredAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_CarrierEntries_CompanyId_BranchId",
                table: "CarrierEntries",
                columns: new[] { "CompanyId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_CarrierEntries_ReversalOfId",
                table: "CarrierEntries",
                column: "ReversalOfId",
                unique: true,
                filter: "[ReversalOfId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CarrierEntries_ReversalOfId_ShippingOrderId",
                table: "CarrierEntries",
                columns: new[] { "ReversalOfId", "ShippingOrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_CarrierEntries_ShippingEventId_Kind",
                table: "CarrierEntries",
                columns: new[] { "ShippingEventId", "Kind" },
                unique: true,
                filter: "[ShippingEventId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CarrierEntries_ShippingEventId_ShippingOrderId_BranchId",
                table: "CarrierEntries",
                columns: new[] { "ShippingEventId", "ShippingOrderId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_CarrierEntries_ShippingOrderId_BranchId_CompanyId",
                table: "CarrierEntries",
                columns: new[] { "ShippingOrderId", "BranchId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_CarrierEntries_ShippingOrderId_Id",
                table: "CarrierEntries",
                columns: new[] { "ShippingOrderId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_CarrierSettlements_BranchId_ClientSettlementKey",
                table: "CarrierSettlements",
                columns: new[] { "BranchId", "ClientSettlementKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CarrierSettlements_BranchId_CompanyId_PostedAtUtc_Id",
                table: "CarrierSettlements",
                columns: new[] { "BranchId", "CompanyId", "PostedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_CarrierSettlements_BranchId_MoneyTransactionId",
                table: "CarrierSettlements",
                columns: new[] { "BranchId", "MoneyTransactionId" });

            migrationBuilder.CreateIndex(
                name: "IX_CarrierSettlements_BranchId_Number",
                table: "CarrierSettlements",
                columns: new[] { "BranchId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CarrierSettlements_CompanyId_BranchId",
                table: "CarrierSettlements",
                columns: new[] { "CompanyId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_CarrierSettlements_MoneyTransactionId",
                table: "CarrierSettlements",
                column: "MoneyTransactionId",
                unique: true,
                filter: "[MoneyTransactionId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CarrierSettlements_PostedById",
                table: "CarrierSettlements",
                column: "PostedById");

            migrationBuilder.CreateIndex(
                name: "IX_CarrierSettlements_ReversalOfId",
                table: "CarrierSettlements",
                column: "ReversalOfId",
                unique: true,
                filter: "[ReversalOfId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CarrierSettlements_ReversalOfId_BranchId_CompanyId",
                table: "CarrierSettlements",
                columns: new[] { "ReversalOfId", "BranchId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_Governorates_Code",
                table: "Governorates",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentReturnLines_PriceLineId",
                table: "ShipmentReturnLines",
                column: "PriceLineId");

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentReturnLines_ReturnId_BranchId",
                table: "ShipmentReturnLines",
                columns: new[] { "ReturnId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentReturnLines_ReturnId_SourceLineNo_Disposition",
                table: "ShipmentReturnLines",
                columns: new[] { "ReturnId", "SourceLineNo", "Disposition" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentReturnLines_SaleInvoiceLineId",
                table: "ShipmentReturnLines",
                column: "SaleInvoiceLineId");

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentReturnLines_SaleReturnLineId",
                table: "ShipmentReturnLines",
                column: "SaleReturnLineId",
                unique: true,
                filter: "[SaleReturnLineId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentReturnLines_SaleReturnLineId_SaleInvoiceLineId",
                table: "ShipmentReturnLines",
                columns: new[] { "SaleReturnLineId", "SaleInvoiceLineId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentReturns_DecidedById",
                table: "ShipmentReturns",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentReturns_ReceivedById",
                table: "ShipmentReturns",
                column: "ReceivedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentReturns_RefusalEventId_ShippingOrderId_BranchId",
                table: "ShipmentReturns",
                columns: new[] { "RefusalEventId", "ShippingOrderId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentReturns_SaleReturnId",
                table: "ShipmentReturns",
                column: "SaleReturnId",
                unique: true,
                filter: "[SaleReturnId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentReturns_SaleReturnId_BranchId",
                table: "ShipmentReturns",
                columns: new[] { "SaleReturnId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentReturns_ShippingOrderId",
                table: "ShipmentReturns",
                column: "ShippingOrderId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentReturns_ShippingOrderId_BranchId",
                table: "ShipmentReturns",
                columns: new[] { "ShippingOrderId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShippingCompanies_NormalizedName",
                table: "ShippingCompanies",
                column: "NormalizedName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShippingCustomerEffects_CreatedById",
                table: "ShippingCustomerEffects",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShippingCustomerEffects_EventId_ShippingOrderId_BranchId",
                table: "ShippingCustomerEffects",
                columns: new[] { "EventId", "ShippingOrderId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShippingCustomerEffects_ShippingOrderId_BranchId_CustomerId",
                table: "ShippingCustomerEffects",
                columns: new[] { "ShippingOrderId", "BranchId", "CustomerId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShippingCustomerEffects_ShippingOrderId_Kind",
                table: "ShippingCustomerEffects",
                columns: new[] { "ShippingOrderId", "Kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShippingEvents_ActorId",
                table: "ShippingEvents",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_ShippingEvents_ShippingOrderId_BranchId",
                table: "ShippingEvents",
                columns: new[] { "ShippingOrderId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShippingEvents_ShippingOrderId_EventKey",
                table: "ShippingEvents",
                columns: new[] { "ShippingOrderId", "EventKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShippingEvents_ShippingOrderId_EventType",
                table: "ShippingEvents",
                columns: new[] { "ShippingOrderId", "EventType" },
                unique: true,
                filter: "[EventType] <> 8");

            migrationBuilder.CreateIndex(
                name: "IX_ShippingOrders_BranchId_CompanyId_Status_CreatedAtUtc",
                table: "ShippingOrders",
                columns: new[] { "BranchId", "CompanyId", "Status", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ShippingOrders_BranchId_Number",
                table: "ShippingOrders",
                columns: new[] { "BranchId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShippingOrders_CompanyId_TrackingNo",
                table: "ShippingOrders",
                columns: new[] { "CompanyId", "TrackingNo" },
                unique: true,
                filter: "[TrackingNo] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ShippingOrders_CreatedById",
                table: "ShippingOrders",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShippingOrders_CustomerId",
                table: "ShippingOrders",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_ShippingOrders_PriceDocumentId",
                table: "ShippingOrders",
                column: "PriceDocumentId",
                unique: true,
                filter: "[PriceDocumentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ShippingOrders_PriceDocumentId_BranchId",
                table: "ShippingOrders",
                columns: new[] { "PriceDocumentId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShippingOrders_RateId_CompanyId_GovernorateId",
                table: "ShippingOrders",
                columns: new[] { "RateId", "CompanyId", "GovernorateId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShippingOrders_SaleInvoiceId",
                table: "ShippingOrders",
                column: "SaleInvoiceId",
                unique: true,
                filter: "[SaleInvoiceId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ShippingOrders_SaleInvoiceId_BranchId",
                table: "ShippingOrders",
                columns: new[] { "SaleInvoiceId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShippingOrders_WebOrderKey",
                table: "ShippingOrders",
                column: "WebOrderKey",
                unique: true,
                filter: "[WebOrderKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ShippingRates_CompanyId_GovernorateId",
                table: "ShippingRates",
                columns: new[] { "CompanyId", "GovernorateId" },
                unique: true,
                filter: "[EffectiveToUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ShippingRates_CompanyId_GovernorateId_EffectiveFromUtc",
                table: "ShippingRates",
                columns: new[] { "CompanyId", "GovernorateId", "EffectiveFromUtc" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShippingRates_CreatedById",
                table: "ShippingRates",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShippingRates_GovernorateId",
                table: "ShippingRates",
                column: "GovernorateId");

            migrationBuilder.AddForeignKey(
                name: "FK_CustomerEntries_ShippingCustomerEffects_ShippingEffectId_CustomerId_BranchId",
                table: "CustomerEntries",
                columns: new[] { "ShippingEffectId", "CustomerId", "BranchId" },
                principalTable: "ShippingCustomerEffects",
                principalColumns: new[] { "Id", "CustomerId", "BranchId" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CustomerEntries_ShippingCustomerEffects_ShippingEffectId_CustomerId_BranchId",
                table: "CustomerEntries");

            migrationBuilder.DropTable(
                name: "CarrierEntries");

            migrationBuilder.DropTable(
                name: "ShipmentReturnLines");

            migrationBuilder.DropTable(
                name: "ShippingCustomerEffects");

            migrationBuilder.DropTable(
                name: "CarrierAllocations");

            migrationBuilder.DropTable(
                name: "ShipmentReturns");

            migrationBuilder.DropTable(
                name: "CarrierSettlements");

            migrationBuilder.DropTable(
                name: "ShippingEvents");

            migrationBuilder.DropTable(
                name: "CarrierBranchBalances");

            migrationBuilder.DropTable(
                name: "ShippingOrders");

            migrationBuilder.DropTable(
                name: "ShippingRates");

            migrationBuilder.DropTable(
                name: "Governorates");

            migrationBuilder.DropTable(
                name: "ShippingCompanies");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_PriceDocuments_Id_BranchId",
                table: "PriceDocuments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MoneyTransactions_Kind",
                table: "MoneyTransactions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MoneyTransactions_Reversal",
                table: "MoneyTransactions");

            migrationBuilder.DropIndex(
                name: "IX_CustomerEntries_ShippingEffectId",
                table: "CustomerEntries");

            migrationBuilder.DropIndex(
                name: "IX_CustomerEntries_ShippingEffectId_CustomerId_BranchId",
                table: "CustomerEntries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CustomerEntries_Source",
                table: "CustomerEntries");

            migrationBuilder.DropColumn(
                name: "ShippingEffectId",
                table: "CustomerEntries");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MoneyTransactions_Kind",
                table: "MoneyTransactions",
                sql: "[Kind] BETWEEN 1 AND 12");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MoneyTransactions_Reversal",
                table: "MoneyTransactions",
                sql: "[ReversalOfId] IS NULL OR ([ReversalOfId] <> [Id] AND [Kind] IN (5, 6, 11))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CustomerEntries_Source",
                table: "CustomerEntries",
                sql: "([Kind] = 1 AND [SignedAmount] > 0 AND [SaleInvoiceId] IS NOT NULL\n    AND [SaleReturnId] IS NULL AND [PaymentId] IS NULL AND [CancellationId] IS NULL AND [ReversalOfEntryId] IS NULL)\nOR ([Kind] = 3 AND [SignedAmount] < 0 AND [SaleReturnId] IS NOT NULL\n    AND [SaleInvoiceId] IS NULL AND [PaymentId] IS NULL AND [CancellationId] IS NULL AND [ReversalOfEntryId] IS NULL)\nOR (([Kind] = 2 AND [SignedAmount] < 0 OR [Kind] = 4 AND [SignedAmount] > 0)\n    AND [PaymentId] IS NOT NULL AND [SaleInvoiceId] IS NULL AND [SaleReturnId] IS NULL\n    AND [CancellationId] IS NULL AND [ReversalOfEntryId] IS NULL)\nOR ([Kind] = 5 AND [SignedAmount] <> 0 AND [ReversalOfEntryId] IS NOT NULL\n    AND [ReversalOfEntryId] <> [Id] AND [SaleInvoiceId] IS NULL AND [SaleReturnId] IS NULL\n    AND (([PaymentId] IS NULL AND [CancellationId] IS NOT NULL)\n      OR ([PaymentId] IS NOT NULL AND [CancellationId] IS NULL)))");
        }
    }
}
