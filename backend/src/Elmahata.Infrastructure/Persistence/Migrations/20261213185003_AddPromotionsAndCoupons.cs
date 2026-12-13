using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elmahata.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPromotionsAndCoupons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_CustomerAccounts_Id_CustomerId",
                table: "CustomerAccounts",
                columns: new[] { "Id", "CustomerId" });

            migrationBuilder.CreateTable(
                name: "Coupons",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    NormalizedCode = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Coupons", x => x.Id);
                    table.CheckConstraint("CK_Coupons_Terms", "LEN([NormalizedCode]) > 0 AND [Status] BETWEEN 1 AND 3");
                });

            migrationBuilder.CreateTable(
                name: "PriceDocuments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Channel = table.Column<byte>(type: "tinyint", nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    SaleInvoiceId = table.Column<long>(type: "bigint", nullable: true),
                    WebOrderKey = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CustomerId = table.Column<int>(type: "int", nullable: true),
                    AccountId = table.Column<int>(type: "int", nullable: true),
                    PricedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    QuoteFingerprint = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    GoodsGross = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    GoodsNet = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    DeliveryFee = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Total = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PriceDocuments", x => x.Id);
                    table.CheckConstraint("CK_PriceDocuments_Fingerprint", "LEN([QuoteFingerprint]) = 64");
                    table.CheckConstraint("CK_PriceDocuments_Source", "([Channel] = 1 AND [SaleInvoiceId] IS NOT NULL AND [WebOrderKey] IS NULL AND [AccountId] IS NULL)\nOR ([Channel] = 2 AND [SaleInvoiceId] IS NULL AND [WebOrderKey] IS NOT NULL\n    AND [WebOrderKey] <> '00000000-0000-0000-0000-000000000000' AND ([AccountId] IS NULL OR [CustomerId] IS NOT NULL))");
                    table.CheckConstraint("CK_PriceDocuments_Totals", "[GoodsNet] >= 0 AND [GoodsGross] >= [GoodsNet] AND [DeliveryFee] >= 0 AND [Total] = [GoodsNet] + [DeliveryFee]");
                    table.ForeignKey(
                        name: "FK_PriceDocuments_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PriceDocuments_CustomerAccounts_AccountId_CustomerId",
                        columns: x => new { x.AccountId, x.CustomerId },
                        principalTable: "CustomerAccounts",
                        principalColumns: new[] { "Id", "CustomerId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PriceDocuments_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PriceDocuments_SaleInvoices_SaleInvoiceId_BranchId",
                        columns: x => new { x.SaleInvoiceId, x.BranchId },
                        principalTable: "SaleInvoices",
                        principalColumns: new[] { "Id", "BranchId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Promotions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Channel = table.Column<byte>(type: "tinyint", nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: true),
                    Kind = table.Column<byte>(type: "tinyint", nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Promotions", x => x.Id);
                    table.CheckConstraint("CK_Promotions_Scope", "[Channel] IN (1, 2) AND [Status] IN (1, 2, 3) AND ([Kind] = 1 OR ([Kind] = 2 AND [Channel] = 2))");
                    table.ForeignKey(
                        name: "FK_Promotions_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CouponVersions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CouponId = table.Column<long>(type: "bigint", nullable: false),
                    VersionNo = table.Column<int>(type: "int", nullable: false),
                    StartsAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndsAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedById = table.Column<int>(type: "int", nullable: false),
                    Mode = table.Column<int>(type: "int", nullable: false),
                    Value = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    MaxDiscount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    MaxUsers = table.Column<int>(type: "int", nullable: true),
                    AllowOnDiscountedItems = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    Audience = table.Column<byte>(type: "tinyint", nullable: false),
                    PublishedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SupersededAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CouponVersions", x => x.Id);
                    table.UniqueConstraint("AK_CouponVersions_CouponId_Id", x => new { x.CouponId, x.Id });
                    table.CheckConstraint("CK_CouponVersions_Period", "[VersionNo] > 0 AND [StartsAtUtc] < [EndsAtUtc]\nAND ([PublishedAtUtc] IS NULL OR [PublishedAtUtc] >= [CreatedAtUtc])\nAND ([SupersededAtUtc] IS NULL OR ([PublishedAtUtc] IS NOT NULL AND [SupersededAtUtc] >= [PublishedAtUtc]))");
                    table.CheckConstraint("CK_CouponVersions_Terms", "[Mode] IN (1, 2) AND [Value] > 0 AND ([Mode] = 1 OR [Value] <= 100) AND [Audience] IN (1, 2)\nAND ([MaxDiscount] IS NULL OR [MaxDiscount] > 0) AND ([MaxUsers] IS NULL OR [MaxUsers] > 0)");
                    table.ForeignKey(
                        name: "FK_CouponVersions_Coupons_CouponId",
                        column: x => x.CouponId,
                        principalTable: "Coupons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CouponVersions_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PriceLines",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PriceDocumentId = table.Column<long>(type: "bigint", nullable: false),
                    LineNo = table.Column<int>(type: "int", nullable: false),
                    SaleInvoiceLineId = table.Column<long>(type: "bigint", nullable: true),
                    VariantId = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    BaseUnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ChargedUnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    MinUnitPriceSnapshot = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    NetAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    IsBasketExtra = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PriceLines", x => x.Id);
                    table.CheckConstraint("CK_PriceLines_Amounts", "[LineNo] > 0 AND [Quantity] > 0 AND ([IsBasketExtra] = 0 OR ([Quantity] = 1 AND [SaleInvoiceLineId] IS NULL))\nAND [BaseUnitPrice] >= [ChargedUnitPrice] AND [ChargedUnitPrice] >= 0 AND [MinUnitPriceSnapshot] >= 0\nAND [NetAmount] BETWEEN 0 AND [ChargedUnitPrice] * [Quantity]");
                    table.ForeignKey(
                        name: "FK_PriceLines_PriceDocuments_PriceDocumentId",
                        column: x => x.PriceDocumentId,
                        principalTable: "PriceDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PriceLines_ProductVariants_VariantId",
                        column: x => x.VariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PriceLines_SaleInvoiceLines_SaleInvoiceLineId",
                        column: x => x.SaleInvoiceLineId,
                        principalTable: "SaleInvoiceLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BenefitUses",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PriceDocumentId = table.Column<long>(type: "bigint", nullable: false),
                    PromotionId = table.Column<long>(type: "bigint", nullable: true),
                    CouponId = table.Column<long>(type: "bigint", nullable: true),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    AccountId = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    ReservedUntilUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReusedFromId = table.Column<long>(type: "bigint", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BenefitUses", x => x.Id);
                    table.CheckConstraint("CK_BenefitUses_Source", "([PromotionId] IS NOT NULL AND [CouponId] IS NULL AND [ReusedFromId] IS NULL)\nOR ([PromotionId] IS NULL AND [CouponId] IS NOT NULL AND [AccountId] IS NOT NULL\n    AND ([ReusedFromId] IS NULL OR [ReusedFromId] <> [Id]))");
                    table.CheckConstraint("CK_BenefitUses_State", "[Status] BETWEEN 1 AND 5 AND [UpdatedAtUtc] >= [CreatedAtUtc]\nAND ([ReservedUntilUtc] IS NULL OR [ReservedUntilUtc] > [CreatedAtUtc])\nAND ([Status] <> 1 OR [ReservedUntilUtc] IS NOT NULL) AND ([Status] <> 4 OR [CouponId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_BenefitUses_BenefitUses_ReusedFromId",
                        column: x => x.ReusedFromId,
                        principalTable: "BenefitUses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BenefitUses_Coupons_CouponId",
                        column: x => x.CouponId,
                        principalTable: "Coupons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BenefitUses_CustomerAccounts_AccountId_CustomerId",
                        columns: x => new { x.AccountId, x.CustomerId },
                        principalTable: "CustomerAccounts",
                        principalColumns: new[] { "Id", "CustomerId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BenefitUses_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BenefitUses_PriceDocuments_PriceDocumentId",
                        column: x => x.PriceDocumentId,
                        principalTable: "PriceDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BenefitUses_Promotions_PromotionId",
                        column: x => x.PromotionId,
                        principalTable: "Promotions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PromotionVersions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PromotionId = table.Column<long>(type: "bigint", nullable: false),
                    VersionNo = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    StartsAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndsAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedById = table.Column<int>(type: "int", nullable: false),
                    PublishedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SupersededAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DisplayPeriod = table.Column<byte>(type: "tinyint", nullable: false),
                    CustomerLimit = table.Column<int>(type: "int", nullable: true),
                    AllBasketGoods = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromotionVersions", x => x.Id);
                    table.CheckConstraint("CK_PromotionVersions_Period", "[VersionNo] > 0 AND [StartsAtUtc] < [EndsAtUtc]\nAND ([PublishedAtUtc] IS NULL OR [PublishedAtUtc] >= [CreatedAtUtc])\nAND ([SupersededAtUtc] IS NULL OR ([PublishedAtUtc] IS NOT NULL AND [SupersededAtUtc] >= [PublishedAtUtc]))");
                    table.CheckConstraint("CK_PromotionVersions_Terms", "LEN([Name]) > 0 AND [DisplayPeriod] BETWEEN 1 AND 5 AND ([CustomerLimit] IS NULL OR [CustomerLimit] > 0)");
                    table.ForeignKey(
                        name: "FK_PromotionVersions_Promotions_PromotionId",
                        column: x => x.PromotionId,
                        principalTable: "Promotions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PromotionVersions_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CouponDistributions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CouponId = table.Column<long>(type: "bigint", nullable: false),
                    CouponVersionId = table.Column<long>(type: "bigint", nullable: false),
                    SelectionMode = table.Column<byte>(type: "tinyint", nullable: false),
                    RequestedCount = table.Column<int>(type: "int", nullable: false),
                    CreatedById = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RequestKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CouponDistributions", x => x.Id);
                    table.UniqueConstraint("AK_CouponDistributions_CouponId_Id", x => new { x.CouponId, x.Id });
                    table.CheckConstraint("CK_CouponDistributions_Terms", "[SelectionMode] IN (1, 2) AND [RequestedCount] > 0 AND LEN([RequestKey]) > 0");
                    table.ForeignKey(
                        name: "FK_CouponDistributions_CouponVersions_CouponId_CouponVersionId",
                        columns: x => new { x.CouponId, x.CouponVersionId },
                        principalTable: "CouponVersions",
                        principalColumns: new[] { "CouponId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CouponDistributions_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BenefitEvents",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BenefitUseId = table.Column<long>(type: "bigint", nullable: false),
                    EventKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    FromStatus = table.Column<byte>(type: "tinyint", nullable: true),
                    ToStatus = table.Column<byte>(type: "tinyint", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ActorId = table.Column<int>(type: "int", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CorrectionKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BenefitEvents", x => x.Id);
                    table.CheckConstraint("CK_BenefitEvents_State", "LEN([EventKey]) > 0 AND [ToStatus] BETWEEN 1 AND 5 AND ([FromStatus] IS NULL OR [FromStatus] BETWEEN 1 AND 5)");
                    table.ForeignKey(
                        name: "FK_BenefitEvents_BenefitUses_BenefitUseId",
                        column: x => x.BenefitUseId,
                        principalTable: "BenefitUses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BenefitEvents_Users_ActorId",
                        column: x => x.ActorId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BasketTiers",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    VersionId = table.Column<long>(type: "bigint", nullable: false),
                    Threshold = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ExtraVariantId = table.Column<int>(type: "int", nullable: false),
                    Mode = table.Column<byte>(type: "tinyint", nullable: false),
                    Value = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BasketTiers", x => x.Id);
                    table.UniqueConstraint("AK_BasketTiers_VersionId_Id", x => new { x.VersionId, x.Id });
                    table.CheckConstraint("CK_BasketTiers_Offer", "[Threshold] > 0 AND (([Mode] = 1 AND [Value] > 0 AND [Value] <= 100) OR ([Mode] = 2 AND [Value] >= 0))");
                    table.ForeignKey(
                        name: "FK_BasketTiers_ProductVariants_ExtraVariantId",
                        column: x => x.ExtraVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BasketTiers_PromotionVersions_VersionId",
                        column: x => x.VersionId,
                        principalTable: "PromotionVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PromotionTargets",
                columns: table => new
                {
                    VersionId = table.Column<long>(type: "bigint", nullable: false),
                    VariantId = table.Column<int>(type: "int", nullable: false),
                    Mode = table.Column<byte>(type: "tinyint", nullable: true),
                    Value = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromotionTargets", x => new { x.VersionId, x.VariantId });
                    table.CheckConstraint("CK_PromotionTargets_Offer", "([Mode] IS NULL AND [Value] IS NULL) OR ([Mode] IS NOT NULL AND [Value] IS NOT NULL AND (([Mode] = 1 AND [Value] > 0 AND [Value] <= 100) OR ([Mode] = 2 AND [Value] >= 0)))");
                    table.ForeignKey(
                        name: "FK_PromotionTargets_ProductVariants_VariantId",
                        column: x => x.VariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PromotionTargets_PromotionVersions_VersionId",
                        column: x => x.VersionId,
                        principalTable: "PromotionVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CouponRecipients",
                columns: table => new
                {
                    CouponId = table.Column<long>(type: "bigint", nullable: false),
                    AccountId = table.Column<int>(type: "int", nullable: false),
                    DistributionId = table.Column<long>(type: "bigint", nullable: false),
                    AssignedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CouponRecipients", x => new { x.CouponId, x.AccountId });
                    table.ForeignKey(
                        name: "FK_CouponRecipients_CouponDistributions_CouponId_DistributionId",
                        columns: x => new { x.CouponId, x.DistributionId },
                        principalTable: "CouponDistributions",
                        principalColumns: new[] { "CouponId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CouponRecipients_CustomerAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "CustomerAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DiscountAllocations",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PriceLineId = table.Column<long>(type: "bigint", nullable: false),
                    Source = table.Column<byte>(type: "tinyint", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    TitleSnapshot = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    PromotionVersionId = table.Column<long>(type: "bigint", nullable: true),
                    CouponVersionId = table.Column<long>(type: "bigint", nullable: true),
                    TierId = table.Column<long>(type: "bigint", nullable: true),
                    BenefitUseId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiscountAllocations", x => x.Id);
                    table.CheckConstraint("CK_DiscountAllocations_Amount", "[Amount] > 0 AND LEN([TitleSnapshot]) > 0");
                    table.CheckConstraint("CK_DiscountAllocations_Source", "([Source] IN (1, 2) AND [PromotionVersionId] IS NOT NULL AND [CouponVersionId] IS NULL\n    AND (([Source] = 1 AND [TierId] IS NULL) OR ([Source] = 2 AND [TierId] IS NOT NULL)))\nOR ([Source] IN (3, 4) AND [PromotionVersionId] IS NULL AND [CouponVersionId] IS NULL\n    AND [TierId] IS NULL AND [BenefitUseId] IS NULL)\nOR ([Source] = 5 AND [PromotionVersionId] IS NULL AND [CouponVersionId] IS NOT NULL\n    AND [TierId] IS NULL AND [BenefitUseId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_DiscountAllocations_BasketTiers_PromotionVersionId_TierId",
                        columns: x => new { x.PromotionVersionId, x.TierId },
                        principalTable: "BasketTiers",
                        principalColumns: new[] { "VersionId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DiscountAllocations_BenefitUses_BenefitUseId",
                        column: x => x.BenefitUseId,
                        principalTable: "BenefitUses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DiscountAllocations_CouponVersions_CouponVersionId",
                        column: x => x.CouponVersionId,
                        principalTable: "CouponVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DiscountAllocations_PriceLines_PriceLineId",
                        column: x => x.PriceLineId,
                        principalTable: "PriceLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DiscountAllocations_PromotionVersions_PromotionVersionId",
                        column: x => x.PromotionVersionId,
                        principalTable: "PromotionVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BasketTiers_ExtraVariantId",
                table: "BasketTiers",
                column: "ExtraVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_BasketTiers_VersionId_Threshold",
                table: "BasketTiers",
                columns: new[] { "VersionId", "Threshold" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BenefitEvents_ActorId",
                table: "BenefitEvents",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_BenefitEvents_BenefitUseId_EventKey",
                table: "BenefitEvents",
                columns: new[] { "BenefitUseId", "EventKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BenefitUses_AccountId_CustomerId",
                table: "BenefitUses",
                columns: new[] { "AccountId", "CustomerId" });

            migrationBuilder.CreateIndex(
                name: "IX_BenefitUses_CouponId_AccountId_Status",
                table: "BenefitUses",
                columns: new[] { "CouponId", "AccountId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_BenefitUses_CustomerId",
                table: "BenefitUses",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_BenefitUses_OneCouponPerDocument",
                table: "BenefitUses",
                column: "PriceDocumentId",
                unique: true,
                filter: "[CouponId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_BenefitUses_PriceDocumentId_PromotionId",
                table: "BenefitUses",
                columns: new[] { "PriceDocumentId", "PromotionId" },
                unique: true,
                filter: "[PromotionId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_BenefitUses_PromotionId_CustomerId_Status",
                table: "BenefitUses",
                columns: new[] { "PromotionId", "CustomerId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_BenefitUses_ReusedFromId",
                table: "BenefitUses",
                column: "ReusedFromId");

            migrationBuilder.CreateIndex(
                name: "IX_BenefitUses_Status_ReservedUntilUtc",
                table: "BenefitUses",
                columns: new[] { "Status", "ReservedUntilUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_CouponDistributions_CouponId_CouponVersionId",
                table: "CouponDistributions",
                columns: new[] { "CouponId", "CouponVersionId" });

            migrationBuilder.CreateIndex(
                name: "IX_CouponDistributions_CouponId_RequestKey",
                table: "CouponDistributions",
                columns: new[] { "CouponId", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CouponDistributions_CreatedById",
                table: "CouponDistributions",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_CouponRecipients_AccountId_CouponId",
                table: "CouponRecipients",
                columns: new[] { "AccountId", "CouponId" });

            migrationBuilder.CreateIndex(
                name: "IX_CouponRecipients_CouponId_DistributionId",
                table: "CouponRecipients",
                columns: new[] { "CouponId", "DistributionId" });

            migrationBuilder.CreateIndex(
                name: "IX_Coupons_NormalizedCode",
                table: "Coupons",
                column: "NormalizedCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CouponVersions_CouponId_VersionNo",
                table: "CouponVersions",
                columns: new[] { "CouponId", "VersionNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CouponVersions_CreatedById",
                table: "CouponVersions",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountAllocations_BenefitUseId",
                table: "DiscountAllocations",
                column: "BenefitUseId");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountAllocations_CouponVersionId",
                table: "DiscountAllocations",
                column: "CouponVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountAllocations_OneAutomaticOffer",
                table: "DiscountAllocations",
                column: "PriceLineId",
                unique: true,
                filter: "[Source] IN (1, 2)");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountAllocations_PromotionVersionId_TierId",
                table: "DiscountAllocations",
                columns: new[] { "PromotionVersionId", "TierId" });

            migrationBuilder.CreateIndex(
                name: "IX_PriceDocuments_AccountId_CustomerId",
                table: "PriceDocuments",
                columns: new[] { "AccountId", "CustomerId" });

            migrationBuilder.CreateIndex(
                name: "IX_PriceDocuments_BranchId_PricedAtUtc",
                table: "PriceDocuments",
                columns: new[] { "BranchId", "PricedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_PriceDocuments_CustomerId",
                table: "PriceDocuments",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_PriceDocuments_SaleInvoiceId",
                table: "PriceDocuments",
                column: "SaleInvoiceId",
                unique: true,
                filter: "[SaleInvoiceId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PriceDocuments_SaleInvoiceId_BranchId",
                table: "PriceDocuments",
                columns: new[] { "SaleInvoiceId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_PriceDocuments_WebOrderKey",
                table: "PriceDocuments",
                column: "WebOrderKey",
                unique: true,
                filter: "[WebOrderKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PriceLines_PriceDocumentId_LineNo",
                table: "PriceLines",
                columns: new[] { "PriceDocumentId", "LineNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PriceLines_SaleInvoiceLineId",
                table: "PriceLines",
                column: "SaleInvoiceLineId",
                unique: true,
                filter: "[SaleInvoiceLineId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PriceLines_VariantId",
                table: "PriceLines",
                column: "VariantId");

            migrationBuilder.CreateIndex(
                name: "IX_Promotions_BranchId",
                table: "Promotions",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_Promotions_Channel_BranchId_Status",
                table: "Promotions",
                columns: new[] { "Channel", "BranchId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_PromotionTargets_VariantId",
                table: "PromotionTargets",
                column: "VariantId");

            migrationBuilder.CreateIndex(
                name: "IX_PromotionVersions_CreatedById",
                table: "PromotionVersions",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_PromotionVersions_PromotionId_StartsAtUtc_EndsAtUtc",
                table: "PromotionVersions",
                columns: new[] { "PromotionId", "StartsAtUtc", "EndsAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_PromotionVersions_PromotionId_VersionNo",
                table: "PromotionVersions",
                columns: new[] { "PromotionId", "VersionNo" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BenefitEvents");

            migrationBuilder.DropTable(
                name: "CouponRecipients");

            migrationBuilder.DropTable(
                name: "DiscountAllocations");

            migrationBuilder.DropTable(
                name: "PromotionTargets");

            migrationBuilder.DropTable(
                name: "CouponDistributions");

            migrationBuilder.DropTable(
                name: "BasketTiers");

            migrationBuilder.DropTable(
                name: "BenefitUses");

            migrationBuilder.DropTable(
                name: "PriceLines");

            migrationBuilder.DropTable(
                name: "CouponVersions");

            migrationBuilder.DropTable(
                name: "PromotionVersions");

            migrationBuilder.DropTable(
                name: "PriceDocuments");

            migrationBuilder.DropTable(
                name: "Coupons");

            migrationBuilder.DropTable(
                name: "Promotions");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_CustomerAccounts_Id_CustomerId",
                table: "CustomerAccounts");
        }
    }
}
