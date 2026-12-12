using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomersAndSales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF EXISTS (SELECT 1 FROM [dbo].[ProductUnits] WHERE [SaleLineId] IS NOT NULL)
                    THROW 51042, 'Existing ProductUnits.SaleLineId values need review. Run docs/deploy/sql/00-group4-legacy-review.sql before migrating.', 1;
                """);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Shifts_Id_BranchId",
                table: "Shifts",
                columns: new[] { "Id", "BranchId" });

            migrationBuilder.CreateTable(
                name: "Customers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FullName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SearchName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Phone = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    NormalizedPhone = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedById = table.Column<int>(type: "int", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedById = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Customers", x => x.Id);
                    table.CheckConstraint("CK_Customers_Identity", "[Id] > 0 AND LEN([FullName]) > 0 AND LEN([NormalizedPhone]) > 0");
                });

            migrationBuilder.CreateTable(
                name: "DamagedStockLevels",
                columns: table => new
                {
                    VariantId = table.Column<int>(type: "int", nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    CarryingCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DamagedStockLevels", x => new { x.VariantId, x.BranchId });
                    table.CheckConstraint("CK_DamagedStockLevels_Inventory", "[Quantity] >= 0 AND [CarryingCost] >= 0 AND ([Quantity] > 0 OR [CarryingCost] = 0)");
                    table.ForeignKey(
                        name: "FK_DamagedStockLevels_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DamagedStockLevels_ProductVariants_VariantId",
                        column: x => x.VariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CustomerBranchBalances",
                columns: table => new
                {
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    Balance = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerBranchBalances", x => new { x.CustomerId, x.BranchId });
                    table.ForeignKey(
                        name: "FK_CustomerBranchBalances_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerBranchBalances_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SaleInvoices",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Number = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    PostedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PostedById = table.Column<int>(type: "int", nullable: false),
                    ShiftId = table.Column<long>(type: "bigint", nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: true),
                    CustomerNameSnapshot = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CustomerPhoneSnapshot = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    GrossGoods = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    LineDiscountTotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    InvoiceDiscountTotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    GoodsNet = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    DeliveryFee = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Total = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PaidAtPosting = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ExchangeOffsetAtPosting = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    DueAtPosting = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    UsedAccountCreditAtPosting = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    DiscountSource = table.Column<int>(type: "int", nullable: true),
                    DiscountMode = table.Column<int>(type: "int", nullable: true),
                    DiscountInput = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    DiscountReason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    IsDelivery = table.Column<bool>(type: "bit", nullable: false),
                    RecipientName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    RecipientPhone = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Governorate = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    City = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Address = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    PostalCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedById = table.Column<int>(type: "int", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedById = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SaleInvoices", x => x.Id);
                    table.UniqueConstraint("AK_SaleInvoices_Id_BranchId", x => new { x.Id, x.BranchId });
                    table.UniqueConstraint("AK_SaleInvoices_Id_BranchId_ShiftId", x => new { x.Id, x.BranchId, x.ShiftId });
                    table.CheckConstraint("CK_SaleInvoices_Amounts", "[GrossGoods] >= 0 AND [LineDiscountTotal] >= 0 AND [InvoiceDiscountTotal] >= 0\nAND [GoodsNet] >= 0 AND [GoodsNet] = [GrossGoods] - [LineDiscountTotal] - [InvoiceDiscountTotal]\nAND [DeliveryFee] >= 0 AND [Total] = [GoodsNet] + [DeliveryFee]\nAND [PaidAtPosting] >= 0 AND [ExchangeOffsetAtPosting] >= 0 AND [UsedAccountCreditAtPosting] >= 0\nAND [DueAtPosting] >= 0\nAND [DueAtPosting] = [Total] - [PaidAtPosting] - [ExchangeOffsetAtPosting] - [UsedAccountCreditAtPosting]");
                    table.CheckConstraint("CK_SaleInvoices_Customer", "[CustomerId] IS NOT NULL OR ([IsDelivery] = 0 AND [DueAtPosting] = 0 AND [UsedAccountCreditAtPosting] = 0)");
                    table.CheckConstraint("CK_SaleInvoices_Delivery", "[IsDelivery] = 1 OR [DeliveryFee] = 0");
                    table.CheckConstraint("CK_SaleInvoices_Discount", "([DiscountSource] IS NULL AND [DiscountMode] IS NULL AND [DiscountInput] IS NULL AND [InvoiceDiscountTotal] = 0)\nOR ([DiscountSource] IS NOT NULL AND [DiscountSource] IN (1, 2)\n    AND [DiscountMode] IS NOT NULL AND [DiscountMode] IN (1, 2)\n    AND [DiscountInput] IS NOT NULL AND [DiscountInput] >= 0\n    AND ([DiscountMode] = 1 OR [DiscountInput] <= 100))");
                    table.CheckConstraint("CK_SaleInvoices_Status", "[Status] IN (1, 2)");
                    table.ForeignKey(
                        name: "FK_SaleInvoices_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleInvoices_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleInvoices_Shifts_ShiftId_BranchId",
                        columns: x => new { x.ShiftId, x.BranchId },
                        principalTable: "Shifts",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleInvoices_Users_PostedById",
                        column: x => x.PostedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SaleCancellations",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SaleInvoiceId = table.Column<long>(type: "bigint", nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    ShiftId = table.Column<long>(type: "bigint", nullable: false),
                    CancelledAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CancelledById = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SaleCancellations", x => x.Id);
                    table.UniqueConstraint("AK_SaleCancellations_Id_BranchId", x => new { x.Id, x.BranchId });
                    table.ForeignKey(
                        name: "FK_SaleCancellations_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleCancellations_SaleInvoices_SaleInvoiceId_BranchId_ShiftId",
                        columns: x => new { x.SaleInvoiceId, x.BranchId, x.ShiftId },
                        principalTable: "SaleInvoices",
                        principalColumns: new[] { "Id", "BranchId", "ShiftId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleCancellations_Shifts_ShiftId_BranchId",
                        columns: x => new { x.ShiftId, x.BranchId },
                        principalTable: "Shifts",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleCancellations_Users_CancelledById",
                        column: x => x.CancelledById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SaleInvoiceLines",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InvoiceId = table.Column<long>(type: "bigint", nullable: false),
                    LineNo = table.Column<int>(type: "int", nullable: false),
                    VariantId = table.Column<int>(type: "int", nullable: false),
                    CategoryIdAtSale = table.Column<int>(type: "int", nullable: true),
                    ProductNameSnapshot = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    VariantLabelSnapshot = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    CodeSnapshot = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    CatalogUnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ChargedUnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    MinimumUnitPriceSnapshot = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    GrossAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    LineDiscount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    AllocatedInvoiceDiscount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    NetAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CostAmount = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    CostUnknown = table.Column<bool>(type: "bit", nullable: false),
                    ReturnAllowed = table.Column<bool>(type: "bit", nullable: false),
                    ReturnDays = table.Column<int>(type: "int", nullable: true),
                    ExchangeDays = table.Column<int>(type: "int", nullable: true),
                    WarrantyDays = table.Column<int>(type: "int", nullable: true),
                    PolicyNotes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    BelowMinimumReason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    NegativeStockReason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SaleInvoiceLines", x => x.Id);
                    table.UniqueConstraint("AK_SaleInvoiceLines_Id_InvoiceId", x => new { x.Id, x.InvoiceId });
                    table.CheckConstraint("CK_SaleInvoiceLines_Amounts", "[LineNo] > 0 AND [Quantity] > 0 AND [CatalogUnitPrice] >= 0 AND [ChargedUnitPrice] >= 0\nAND [ChargedUnitPrice] <= [CatalogUnitPrice] AND [MinimumUnitPriceSnapshot] >= 0\nAND [GrossAmount] = [CatalogUnitPrice] * [Quantity]\nAND [LineDiscount] = ([CatalogUnitPrice] - [ChargedUnitPrice]) * [Quantity]\nAND [AllocatedInvoiceDiscount] >= 0 AND [NetAmount] >= 0\nAND [NetAmount] = [GrossAmount] - [LineDiscount] - [AllocatedInvoiceDiscount] AND [CostAmount] >= 0");
                    table.CheckConstraint("CK_SaleInvoiceLines_Policies", "[ReturnDays] >= 0 AND [ExchangeDays] >= 0 AND [WarrantyDays] >= 0");
                    table.ForeignKey(
                        name: "FK_SaleInvoiceLines_ProductVariants_VariantId",
                        column: x => x.VariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleInvoiceLines_SaleInvoices_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "SaleInvoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SaleReturns",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Number = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    PostedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PostedById = table.Column<int>(type: "int", nullable: false),
                    ShiftId = table.Column<long>(type: "bigint", nullable: false),
                    OriginalInvoiceId = table.Column<long>(type: "bigint", nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: true),
                    GoodsRefund = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    DeliveryFeeRefund = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    TotalCredit = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    DeliveryRefundReason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedById = table.Column<int>(type: "int", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedById = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SaleReturns", x => x.Id);
                    table.UniqueConstraint("AK_SaleReturns_Id_BranchId", x => new { x.Id, x.BranchId });
                    table.UniqueConstraint("AK_SaleReturns_Id_BranchId_ShiftId", x => new { x.Id, x.BranchId, x.ShiftId });
                    table.UniqueConstraint("AK_SaleReturns_Id_OriginalInvoiceId", x => new { x.Id, x.OriginalInvoiceId });
                    table.CheckConstraint("CK_SaleReturns_Amounts", "[GoodsRefund] >= 0 AND [DeliveryFeeRefund] >= 0 AND [TotalCredit] = [GoodsRefund] + [DeliveryFeeRefund]");
                    table.CheckConstraint("CK_SaleReturns_DeliveryReason", "[DeliveryFeeRefund] = 0 OR [DeliveryRefundReason] IS NOT NULL");
                    table.ForeignKey(
                        name: "FK_SaleReturns_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleReturns_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleReturns_SaleInvoices_OriginalInvoiceId_BranchId",
                        columns: x => new { x.OriginalInvoiceId, x.BranchId },
                        principalTable: "SaleInvoices",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleReturns_Shifts_ShiftId_BranchId",
                        columns: x => new { x.ShiftId, x.BranchId },
                        principalTable: "Shifts",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleReturns_Users_PostedById",
                        column: x => x.PostedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SaleLineUnits",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SaleLineId = table.Column<long>(type: "bigint", nullable: false),
                    ProductUnitId = table.Column<long>(type: "bigint", nullable: false),
                    Serial1Snapshot = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Serial2Snapshot = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    ConditionSnapshot = table.Column<byte>(type: "tinyint", nullable: false),
                    UnitCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    NetAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    WarrantyEndsAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SaleLineUnits", x => x.Id);
                    table.UniqueConstraint("AK_SaleLineUnits_Id_SaleLineId", x => new { x.Id, x.SaleLineId });
                    table.CheckConstraint("CK_SaleLineUnits_Amounts", "[NetAmount] >= 0 AND [UnitCost] >= 0");
                    table.CheckConstraint("CK_SaleLineUnits_Condition", "[ConditionSnapshot] IN (1, 2)");
                    table.ForeignKey(
                        name: "FK_SaleLineUnits_ProductUnits_ProductUnitId",
                        column: x => x.ProductUnitId,
                        principalTable: "ProductUnits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleLineUnits_SaleInvoiceLines_SaleLineId",
                        column: x => x.SaleLineId,
                        principalTable: "SaleInvoiceLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Exchanges",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Number = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    PostedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PostedById = table.Column<int>(type: "int", nullable: false),
                    ShiftId = table.Column<long>(type: "bigint", nullable: false),
                    ReturnId = table.Column<long>(type: "bigint", nullable: false),
                    ReplacementInvoiceId = table.Column<long>(type: "bigint", nullable: false),
                    OffsetAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedById = table.Column<int>(type: "int", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedById = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Exchanges", x => x.Id);
                    table.UniqueConstraint("AK_Exchanges_Id_BranchId", x => new { x.Id, x.BranchId });
                    table.CheckConstraint("CK_Exchanges_Offset", "[OffsetAmount] >= 0");
                    table.ForeignKey(
                        name: "FK_Exchanges_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Exchanges_SaleInvoices_ReplacementInvoiceId_BranchId_ShiftId",
                        columns: x => new { x.ReplacementInvoiceId, x.BranchId, x.ShiftId },
                        principalTable: "SaleInvoices",
                        principalColumns: new[] { "Id", "BranchId", "ShiftId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Exchanges_SaleReturns_ReturnId_BranchId_ShiftId",
                        columns: x => new { x.ReturnId, x.BranchId, x.ShiftId },
                        principalTable: "SaleReturns",
                        principalColumns: new[] { "Id", "BranchId", "ShiftId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Exchanges_Shifts_ShiftId_BranchId",
                        columns: x => new { x.ShiftId, x.BranchId },
                        principalTable: "Shifts",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Exchanges_Users_PostedById",
                        column: x => x.PostedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SaleReturnLines",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ReturnId = table.Column<long>(type: "bigint", nullable: false),
                    OriginalInvoiceId = table.Column<long>(type: "bigint", nullable: false),
                    OriginalSaleLineId = table.Column<long>(type: "bigint", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    NetRefund = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ReversedCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    CostUnknown = table.Column<bool>(type: "bit", nullable: false),
                    Disposition = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    ConditionNotes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SaleReturnLines", x => x.Id);
                    table.UniqueConstraint("AK_SaleReturnLines_Id_OriginalSaleLineId", x => new { x.Id, x.OriginalSaleLineId });
                    table.CheckConstraint("CK_SaleReturnLines_Amounts", "[Quantity] > 0 AND [NetRefund] >= 0 AND [ReversedCost] >= 0");
                    table.CheckConstraint("CK_SaleReturnLines_Disposition", "[Disposition] IN (1, 2)");
                    table.ForeignKey(
                        name: "FK_SaleReturnLines_SaleInvoiceLines_OriginalSaleLineId_OriginalInvoiceId",
                        columns: x => new { x.OriginalSaleLineId, x.OriginalInvoiceId },
                        principalTable: "SaleInvoiceLines",
                        principalColumns: new[] { "Id", "InvoiceId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleReturnLines_SaleReturns_ReturnId_OriginalInvoiceId",
                        columns: x => new { x.ReturnId, x.OriginalInvoiceId },
                        principalTable: "SaleReturns",
                        principalColumns: new[] { "Id", "OriginalInvoiceId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CustomerPayments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Number = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    PostedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PostedById = table.Column<int>(type: "int", nullable: false),
                    ShiftId = table.Column<long>(type: "bigint", nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: true),
                    Direction = table.Column<int>(type: "int", nullable: false),
                    Purpose = table.Column<int>(type: "int", nullable: false),
                    PaymentMethodId = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    WalletReference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    InvoiceId = table.Column<long>(type: "bigint", nullable: true),
                    ReturnId = table.Column<long>(type: "bigint", nullable: true),
                    ExchangeId = table.Column<long>(type: "bigint", nullable: true),
                    CancellationId = table.Column<long>(type: "bigint", nullable: true),
                    ReversalOfPaymentId = table.Column<long>(type: "bigint", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedById = table.Column<int>(type: "int", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedById = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerPayments", x => x.Id);
                    table.UniqueConstraint("AK_CustomerPayments_Id_BranchId", x => new { x.Id, x.BranchId });
                    table.CheckConstraint("CK_CustomerPayments_Amounts", "[Direction] IN (1, 2) AND [Amount] > 0");
                    table.CheckConstraint("CK_CustomerPayments_Source", "([Purpose] = 6 AND [ReversalOfPaymentId] IS NOT NULL AND [ReversalOfPaymentId] <> [Id]\n    AND [Reason] IS NOT NULL AND [InvoiceId] IS NULL AND [ReturnId] IS NULL AND [ExchangeId] IS NULL)\nOR ([ReversalOfPaymentId] IS NULL AND [CancellationId] IS NULL AND\n    (([Purpose] = 1 AND [Direction] = 1 AND [InvoiceId] IS NOT NULL AND [ReturnId] IS NULL AND [ExchangeId] IS NULL)\n    OR ([Purpose] = 2 AND [Direction] = 1 AND [CustomerId] IS NOT NULL\n        AND [InvoiceId] IS NULL AND [ReturnId] IS NULL AND [ExchangeId] IS NULL)\n    OR ([Purpose] = 3 AND [Direction] = 2 AND [ReturnId] IS NOT NULL AND [InvoiceId] IS NULL AND [ExchangeId] IS NULL)\n    OR ([Purpose] = 4 AND [ExchangeId] IS NOT NULL AND\n        (([Direction] = 1 AND [InvoiceId] IS NOT NULL AND [ReturnId] IS NULL)\n         OR ([Direction] = 2 AND [ReturnId] IS NOT NULL AND [InvoiceId] IS NULL)))\n    OR ([Purpose] = 5 AND [Direction] = 2 AND [CustomerId] IS NOT NULL AND [Reason] IS NOT NULL\n        AND [InvoiceId] IS NULL AND [ReturnId] IS NULL AND [ExchangeId] IS NULL)))");
                    table.ForeignKey(
                        name: "FK_CustomerPayments_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerPayments_CustomerPayments_ReversalOfPaymentId_BranchId",
                        columns: x => new { x.ReversalOfPaymentId, x.BranchId },
                        principalTable: "CustomerPayments",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerPayments_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerPayments_Exchanges_ExchangeId_BranchId",
                        columns: x => new { x.ExchangeId, x.BranchId },
                        principalTable: "Exchanges",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerPayments_PaymentMethods_PaymentMethodId",
                        column: x => x.PaymentMethodId,
                        principalTable: "PaymentMethods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerPayments_SaleCancellations_CancellationId_BranchId",
                        columns: x => new { x.CancellationId, x.BranchId },
                        principalTable: "SaleCancellations",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerPayments_SaleInvoices_InvoiceId_BranchId",
                        columns: x => new { x.InvoiceId, x.BranchId },
                        principalTable: "SaleInvoices",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerPayments_SaleReturns_ReturnId_BranchId",
                        columns: x => new { x.ReturnId, x.BranchId },
                        principalTable: "SaleReturns",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerPayments_Shifts_ShiftId_BranchId",
                        columns: x => new { x.ShiftId, x.BranchId },
                        principalTable: "Shifts",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerPayments_Users_PostedById",
                        column: x => x.PostedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SaleReturnUnits",
                columns: table => new
                {
                    ReturnLineId = table.Column<long>(type: "bigint", nullable: false),
                    SaleLineUnitId = table.Column<long>(type: "bigint", nullable: false),
                    OriginalSaleLineId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SaleReturnUnits", x => new { x.ReturnLineId, x.SaleLineUnitId });
                    table.ForeignKey(
                        name: "FK_SaleReturnUnits_SaleLineUnits_SaleLineUnitId_OriginalSaleLineId",
                        columns: x => new { x.SaleLineUnitId, x.OriginalSaleLineId },
                        principalTable: "SaleLineUnits",
                        principalColumns: new[] { "Id", "SaleLineId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleReturnUnits_SaleReturnLines_ReturnLineId_OriginalSaleLineId",
                        columns: x => new { x.ReturnLineId, x.OriginalSaleLineId },
                        principalTable: "SaleReturnLines",
                        principalColumns: new[] { "Id", "OriginalSaleLineId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CustomerEntries",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    SignedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    BalanceAfter = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedById = table.Column<int>(type: "int", nullable: false),
                    SaleInvoiceId = table.Column<long>(type: "bigint", nullable: true),
                    SaleReturnId = table.Column<long>(type: "bigint", nullable: true),
                    PaymentId = table.Column<long>(type: "bigint", nullable: true),
                    CancellationId = table.Column<long>(type: "bigint", nullable: true),
                    ReversalOfEntryId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerEntries", x => x.Id);
                    table.UniqueConstraint("AK_CustomerEntries_Id_CustomerId_BranchId", x => new { x.Id, x.CustomerId, x.BranchId });
                    table.CheckConstraint("CK_CustomerEntries_Source", "([Kind] = 1 AND [SignedAmount] > 0 AND [SaleInvoiceId] IS NOT NULL\n    AND [SaleReturnId] IS NULL AND [PaymentId] IS NULL AND [CancellationId] IS NULL AND [ReversalOfEntryId] IS NULL)\nOR ([Kind] = 3 AND [SignedAmount] < 0 AND [SaleReturnId] IS NOT NULL\n    AND [SaleInvoiceId] IS NULL AND [PaymentId] IS NULL AND [CancellationId] IS NULL AND [ReversalOfEntryId] IS NULL)\nOR (([Kind] = 2 AND [SignedAmount] < 0 OR [Kind] = 4 AND [SignedAmount] > 0)\n    AND [PaymentId] IS NOT NULL AND [SaleInvoiceId] IS NULL AND [SaleReturnId] IS NULL\n    AND [CancellationId] IS NULL AND [ReversalOfEntryId] IS NULL)\nOR ([Kind] = 5 AND [SignedAmount] <> 0 AND [ReversalOfEntryId] IS NOT NULL\n    AND [ReversalOfEntryId] <> [Id] AND [SaleInvoiceId] IS NULL AND [SaleReturnId] IS NULL\n    AND (([PaymentId] IS NULL AND [CancellationId] IS NOT NULL)\n      OR ([PaymentId] IS NOT NULL AND [CancellationId] IS NULL)))");
                    table.ForeignKey(
                        name: "FK_CustomerEntries_CustomerBranchBalances_CustomerId_BranchId",
                        columns: x => new { x.CustomerId, x.BranchId },
                        principalTable: "CustomerBranchBalances",
                        principalColumns: new[] { "CustomerId", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerEntries_CustomerEntries_ReversalOfEntryId_CustomerId_BranchId",
                        columns: x => new { x.ReversalOfEntryId, x.CustomerId, x.BranchId },
                        principalTable: "CustomerEntries",
                        principalColumns: new[] { "Id", "CustomerId", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerEntries_CustomerPayments_PaymentId_BranchId",
                        columns: x => new { x.PaymentId, x.BranchId },
                        principalTable: "CustomerPayments",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerEntries_SaleCancellations_CancellationId_BranchId",
                        columns: x => new { x.CancellationId, x.BranchId },
                        principalTable: "SaleCancellations",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerEntries_SaleInvoices_SaleInvoiceId_BranchId",
                        columns: x => new { x.SaleInvoiceId, x.BranchId },
                        principalTable: "SaleInvoices",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerEntries_SaleReturns_SaleReturnId_BranchId",
                        columns: x => new { x.SaleReturnId, x.BranchId },
                        principalTable: "SaleReturns",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerEntries_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProductUnits_SaleLineId",
                table: "ProductUnits",
                column: "SaleLineId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerBranchBalances_BranchId",
                table: "CustomerBranchBalances",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerEntries_BranchId_CustomerId_OccurredAtUtc_Id",
                table: "CustomerEntries",
                columns: new[] { "BranchId", "CustomerId", "OccurredAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerEntries_CancellationId",
                table: "CustomerEntries",
                column: "CancellationId",
                unique: true,
                filter: "[CancellationId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerEntries_CancellationId_BranchId",
                table: "CustomerEntries",
                columns: new[] { "CancellationId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerEntries_CreatedById",
                table: "CustomerEntries",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerEntries_CustomerId_BranchId",
                table: "CustomerEntries",
                columns: new[] { "CustomerId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerEntries_PaymentId",
                table: "CustomerEntries",
                column: "PaymentId",
                unique: true,
                filter: "[PaymentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerEntries_PaymentId_BranchId",
                table: "CustomerEntries",
                columns: new[] { "PaymentId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerEntries_ReversalOfEntryId",
                table: "CustomerEntries",
                column: "ReversalOfEntryId",
                unique: true,
                filter: "[ReversalOfEntryId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerEntries_ReversalOfEntryId_CustomerId_BranchId",
                table: "CustomerEntries",
                columns: new[] { "ReversalOfEntryId", "CustomerId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerEntries_SaleInvoiceId",
                table: "CustomerEntries",
                column: "SaleInvoiceId",
                unique: true,
                filter: "[SaleInvoiceId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerEntries_SaleInvoiceId_BranchId",
                table: "CustomerEntries",
                columns: new[] { "SaleInvoiceId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerEntries_SaleReturnId",
                table: "CustomerEntries",
                column: "SaleReturnId",
                unique: true,
                filter: "[SaleReturnId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerEntries_SaleReturnId_BranchId",
                table: "CustomerEntries",
                columns: new[] { "SaleReturnId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerPayments_BranchId_Number",
                table: "CustomerPayments",
                columns: new[] { "BranchId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CustomerPayments_BranchId_PostedAtUtc_Id",
                table: "CustomerPayments",
                columns: new[] { "BranchId", "PostedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerPayments_CancellationId_BranchId",
                table: "CustomerPayments",
                columns: new[] { "CancellationId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerPayments_CustomerId",
                table: "CustomerPayments",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerPayments_ExchangeId_BranchId",
                table: "CustomerPayments",
                columns: new[] { "ExchangeId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerPayments_InvoiceId_BranchId",
                table: "CustomerPayments",
                columns: new[] { "InvoiceId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerPayments_PaymentMethodId",
                table: "CustomerPayments",
                column: "PaymentMethodId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerPayments_PostedById",
                table: "CustomerPayments",
                column: "PostedById");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerPayments_ReturnId_BranchId",
                table: "CustomerPayments",
                columns: new[] { "ReturnId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerPayments_ReversalOfPaymentId",
                table: "CustomerPayments",
                column: "ReversalOfPaymentId",
                unique: true,
                filter: "[ReversalOfPaymentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerPayments_ReversalOfPaymentId_BranchId",
                table: "CustomerPayments",
                columns: new[] { "ReversalOfPaymentId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerPayments_ShiftId_BranchId",
                table: "CustomerPayments",
                columns: new[] { "ShiftId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerPayments_ShiftId_PostedAtUtc",
                table: "CustomerPayments",
                columns: new[] { "ShiftId", "PostedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Customers_NormalizedPhone",
                table: "Customers",
                column: "NormalizedPhone",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Customers_SearchName",
                table: "Customers",
                column: "SearchName");

            migrationBuilder.CreateIndex(
                name: "IX_DamagedStockLevels_BranchId",
                table: "DamagedStockLevels",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_Exchanges_BranchId_Number",
                table: "Exchanges",
                columns: new[] { "BranchId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Exchanges_BranchId_PostedAtUtc_Id",
                table: "Exchanges",
                columns: new[] { "BranchId", "PostedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Exchanges_PostedById",
                table: "Exchanges",
                column: "PostedById");

            migrationBuilder.CreateIndex(
                name: "IX_Exchanges_ReplacementInvoiceId",
                table: "Exchanges",
                column: "ReplacementInvoiceId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Exchanges_ReplacementInvoiceId_BranchId_ShiftId",
                table: "Exchanges",
                columns: new[] { "ReplacementInvoiceId", "BranchId", "ShiftId" });

            migrationBuilder.CreateIndex(
                name: "IX_Exchanges_ReturnId",
                table: "Exchanges",
                column: "ReturnId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Exchanges_ReturnId_BranchId_ShiftId",
                table: "Exchanges",
                columns: new[] { "ReturnId", "BranchId", "ShiftId" });

            migrationBuilder.CreateIndex(
                name: "IX_Exchanges_ShiftId_BranchId",
                table: "Exchanges",
                columns: new[] { "ShiftId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleCancellations_BranchId",
                table: "SaleCancellations",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_SaleCancellations_CancelledById",
                table: "SaleCancellations",
                column: "CancelledById");

            migrationBuilder.CreateIndex(
                name: "IX_SaleCancellations_SaleInvoiceId",
                table: "SaleCancellations",
                column: "SaleInvoiceId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SaleCancellations_SaleInvoiceId_BranchId_ShiftId",
                table: "SaleCancellations",
                columns: new[] { "SaleInvoiceId", "BranchId", "ShiftId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleCancellations_ShiftId_BranchId",
                table: "SaleCancellations",
                columns: new[] { "ShiftId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleInvoiceLines_CodeSnapshot",
                table: "SaleInvoiceLines",
                column: "CodeSnapshot");

            migrationBuilder.CreateIndex(
                name: "IX_SaleInvoiceLines_InvoiceId_LineNo",
                table: "SaleInvoiceLines",
                columns: new[] { "InvoiceId", "LineNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SaleInvoiceLines_VariantId_InvoiceId",
                table: "SaleInvoiceLines",
                columns: new[] { "VariantId", "InvoiceId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleInvoices_BranchId_Number",
                table: "SaleInvoices",
                columns: new[] { "BranchId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SaleInvoices_BranchId_PostedAtUtc_Id",
                table: "SaleInvoices",
                columns: new[] { "BranchId", "PostedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleInvoices_CustomerId_BranchId_PostedAtUtc",
                table: "SaleInvoices",
                columns: new[] { "CustomerId", "BranchId", "PostedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleInvoices_PostedById",
                table: "SaleInvoices",
                column: "PostedById");

            migrationBuilder.CreateIndex(
                name: "IX_SaleInvoices_ShiftId_BranchId",
                table: "SaleInvoices",
                columns: new[] { "ShiftId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleInvoices_ShiftId_PostedAtUtc",
                table: "SaleInvoices",
                columns: new[] { "ShiftId", "PostedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleLineUnits_ProductUnitId_SaleLineId",
                table: "SaleLineUnits",
                columns: new[] { "ProductUnitId", "SaleLineId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleLineUnits_SaleLineId_ProductUnitId",
                table: "SaleLineUnits",
                columns: new[] { "SaleLineId", "ProductUnitId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturnLines_OriginalSaleLineId",
                table: "SaleReturnLines",
                column: "OriginalSaleLineId");

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturnLines_OriginalSaleLineId_OriginalInvoiceId",
                table: "SaleReturnLines",
                columns: new[] { "OriginalSaleLineId", "OriginalInvoiceId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturnLines_ReturnId_OriginalInvoiceId",
                table: "SaleReturnLines",
                columns: new[] { "ReturnId", "OriginalInvoiceId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturns_BranchId_Number",
                table: "SaleReturns",
                columns: new[] { "BranchId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturns_BranchId_PostedAtUtc_Id",
                table: "SaleReturns",
                columns: new[] { "BranchId", "PostedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturns_CustomerId",
                table: "SaleReturns",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturns_OriginalInvoiceId",
                table: "SaleReturns",
                column: "OriginalInvoiceId",
                unique: true,
                filter: "[DeliveryFeeRefund] > 0");

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturns_OriginalInvoiceId_BranchId",
                table: "SaleReturns",
                columns: new[] { "OriginalInvoiceId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturns_PostedById",
                table: "SaleReturns",
                column: "PostedById");

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturns_ShiftId_BranchId",
                table: "SaleReturns",
                columns: new[] { "ShiftId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturnUnits_ReturnLineId_OriginalSaleLineId",
                table: "SaleReturnUnits",
                columns: new[] { "ReturnLineId", "OriginalSaleLineId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturnUnits_SaleLineUnitId",
                table: "SaleReturnUnits",
                column: "SaleLineUnitId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturnUnits_SaleLineUnitId_OriginalSaleLineId",
                table: "SaleReturnUnits",
                columns: new[] { "SaleLineUnitId", "OriginalSaleLineId" });

            migrationBuilder.Sql(
                """
                IF OBJECT_ID(N'dbo.Group4LegacyCustomerLinks', N'U') IS NOT NULL
                BEGIN
                    EXEC(N'
                        SET IDENTITY_INSERT [dbo].[Customers] ON;
                        BEGIN TRY
                            INSERT INTO [dbo].[Customers]
                                ([Id], [FullName], [SearchName], [Phone], [NormalizedPhone], [IsActive], [CreatedAtUtc])
                            SELECT a.[CustomerId], s.[FullName], s.[SearchName], s.[Phone],
                                s.[NormalizedPhone], s.[IsActive], a.[CreatedAtUtc]
                            FROM [dbo].[CustomerAccounts] AS a
                            INNER JOIN [dbo].[Group4LegacyCustomerLinks] AS s ON s.[CustomerId] = a.[CustomerId];
                        END TRY
                        BEGIN CATCH
                            SET IDENTITY_INSERT [dbo].[Customers] OFF;
                            THROW;
                        END CATCH;
                        SET IDENTITY_INSERT [dbo].[Customers] OFF;
                    ');
                END;

                IF EXISTS (
                    SELECT 1
                    FROM [dbo].[CustomerAccounts] AS account
                    LEFT JOIN [dbo].[Customers] AS customer ON customer.[Id] = account.[CustomerId]
                    WHERE customer.[Id] IS NULL)
                    THROW 51041, 'CustomerAccounts contains unresolved CustomerId values. Run docs/deploy/sql/00-group4-legacy-review.sql and stage verified identities.', 1;

                DROP TABLE IF EXISTS [dbo].[Group4LegacyCustomerLinks];
                """);

            migrationBuilder.Sql(
                """
                INSERT INTO [dbo].[DocumentSequences] ([BranchId], [DocType], [Year], [Prefix], [LastNumber])
                SELECT b.[Id], 11, 0, N'CP', 0
                FROM [dbo].[Branches] AS b
                WHERE NOT EXISTS (
                    SELECT 1 FROM [dbo].[DocumentSequences] AS s
                    WHERE s.[BranchId] = b.[Id] AND s.[DocType] = 11 AND s.[Year] = 0);
                """);

            migrationBuilder.AddForeignKey(
                name: "FK_CustomerAccounts_Customers_CustomerId",
                table: "CustomerAccounts",
                column: "CustomerId",
                principalTable: "Customers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ProductUnits_SaleInvoiceLines_SaleLineId",
                table: "ProductUnits",
                column: "SaleLineId",
                principalTable: "SaleInvoiceLines",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM [dbo].[DocumentSequences] WHERE [DocType] = 11 AND [Year] = 0;");

            migrationBuilder.DropForeignKey(
                name: "FK_CustomerAccounts_Customers_CustomerId",
                table: "CustomerAccounts");

            migrationBuilder.DropForeignKey(
                name: "FK_ProductUnits_SaleInvoiceLines_SaleLineId",
                table: "ProductUnits");

            migrationBuilder.DropTable(
                name: "CustomerEntries");

            migrationBuilder.DropTable(
                name: "DamagedStockLevels");

            migrationBuilder.DropTable(
                name: "SaleReturnUnits");

            migrationBuilder.DropTable(
                name: "CustomerBranchBalances");

            migrationBuilder.DropTable(
                name: "CustomerPayments");

            migrationBuilder.DropTable(
                name: "SaleLineUnits");

            migrationBuilder.DropTable(
                name: "SaleReturnLines");

            migrationBuilder.DropTable(
                name: "Exchanges");

            migrationBuilder.DropTable(
                name: "SaleCancellations");

            migrationBuilder.DropTable(
                name: "SaleInvoiceLines");

            migrationBuilder.DropTable(
                name: "SaleReturns");

            migrationBuilder.DropTable(
                name: "SaleInvoices");

            migrationBuilder.DropTable(
                name: "Customers");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Shifts_Id_BranchId",
                table: "Shifts");

            migrationBuilder.DropIndex(
                name: "IX_ProductUnits_SaleLineId",
                table: "ProductUnits");
        }
    }
}
