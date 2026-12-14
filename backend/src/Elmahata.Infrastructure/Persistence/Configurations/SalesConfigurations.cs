using Elmahata.Domain.Inventory;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class SalesConfigurations :
    IEntityTypeConfiguration<SaleInvoice>,
    IEntityTypeConfiguration<SaleInvoiceLine>,
    IEntityTypeConfiguration<SaleLineUnit>,
    IEntityTypeConfiguration<SaleReturn>,
    IEntityTypeConfiguration<SaleReturnLine>,
    IEntityTypeConfiguration<SaleReturnUnit>,
    IEntityTypeConfiguration<Exchange>,
    IEntityTypeConfiguration<SaleCancellation>,
    IEntityTypeConfiguration<DamagedStockLevel>
{
    public void Configure(EntityTypeBuilder<SaleInvoice> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_SaleInvoices_Status", "[Status] IN (1, 2)");
            table.HasCheckConstraint("CK_SaleInvoices_Amounts", """
                [GrossGoods] >= 0 AND [LineDiscountTotal] >= 0 AND [InvoiceDiscountTotal] >= 0
                AND [GoodsNet] >= 0 AND [GoodsNet] = [GrossGoods] - [LineDiscountTotal] - [InvoiceDiscountTotal]
                AND [DeliveryFee] >= 0 AND [Total] = [GoodsNet] + [DeliveryFee]
                AND [PaidAtPosting] >= 0 AND [ExchangeOffsetAtPosting] >= 0 AND [UsedAccountCreditAtPosting] >= 0
                AND [DueAtPosting] >= 0
                AND [DueAtPosting] = [Total] - [PaidAtPosting] - [ExchangeOffsetAtPosting] - [UsedAccountCreditAtPosting]
                """);
            table.HasCheckConstraint("CK_SaleInvoices_Customer", "[CustomerId] IS NOT NULL OR ([IsDelivery] = 0 AND [DueAtPosting] = 0 AND [UsedAccountCreditAtPosting] = 0)");
            table.HasCheckConstraint("CK_SaleInvoices_Delivery", "[IsDelivery] = 1 OR ([DeliveryFee] = 0 AND [ShippingRateId] IS NULL)");
            table.HasCheckConstraint("CK_SaleInvoices_Discount", """
                ([DiscountSource] IS NULL AND [DiscountMode] IS NULL AND [DiscountInput] IS NULL AND [InvoiceDiscountTotal] = 0)
                OR ([DiscountSource] IS NOT NULL AND [DiscountSource] IN (1, 2)
                    AND [DiscountMode] IS NOT NULL AND [DiscountMode] IN (1, 2)
                    AND [DiscountInput] IS NOT NULL AND [DiscountInput] >= 0
                    AND ([DiscountMode] = 1 OR [DiscountInput] <= 100))
                """);
        });

        builder.Property(invoice => invoice.Number).HasMaxLength(20);
        builder.Property(invoice => invoice.CustomerNameSnapshot).HasMaxLength(200);
        builder.Property(invoice => invoice.CustomerPhoneSnapshot).HasMaxLength(30);
        builder.Property(invoice => invoice.DiscountReason).HasMaxLength(300);
        builder.Property(invoice => invoice.RecipientName).HasMaxLength(200);
        builder.Property(invoice => invoice.RecipientPhone).HasMaxLength(30);
        builder.Property(invoice => invoice.Governorate).HasMaxLength(100);
        builder.Property(invoice => invoice.City).HasMaxLength(100);
        builder.Property(invoice => invoice.Address).HasMaxLength(500);
        builder.Property(invoice => invoice.PostalCode).HasMaxLength(20);
        builder.Property(invoice => invoice.Notes).HasMaxLength(500);

        builder.HasIndex(invoice => new { invoice.BranchId, invoice.Number }).IsUnique();
        builder.HasIndex(invoice => new { invoice.BranchId, invoice.PostedAtUtc, invoice.Id });
        builder.HasIndex(invoice => new { invoice.CustomerId, invoice.BranchId, invoice.PostedAtUtc });
        builder.HasIndex(invoice => new { invoice.ShiftId, invoice.PostedAtUtc });

        builder.HasOne(invoice => invoice.Branch).WithMany()
            .HasForeignKey(invoice => invoice.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(invoice => invoice.PostedBy).WithMany()
            .HasForeignKey(invoice => invoice.PostedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(invoice => invoice.Shift).WithMany()
            .HasForeignKey(invoice => new { invoice.ShiftId, invoice.BranchId })
            .HasPrincipalKey(shift => new { shift.Id, shift.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ShippingRate>().WithMany().HasForeignKey(invoice => invoice.ShippingRateId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(invoice => invoice.Customer).WithMany()
            .HasForeignKey(invoice => invoice.CustomerId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<SaleInvoiceLine> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_SaleInvoiceLines_Amounts", """
                [LineNo] > 0 AND [Quantity] > 0 AND [CatalogUnitPrice] >= 0 AND [ChargedUnitPrice] >= 0
                AND [ChargedUnitPrice] <= [CatalogUnitPrice] AND [MinimumUnitPriceSnapshot] >= 0
                AND [GrossAmount] = [CatalogUnitPrice] * [Quantity]
                AND [LineDiscount] = ([CatalogUnitPrice] - [ChargedUnitPrice]) * [Quantity]
                AND [AllocatedInvoiceDiscount] >= 0 AND [NetAmount] >= 0
                AND [NetAmount] = [GrossAmount] - [LineDiscount] - [AllocatedInvoiceDiscount] AND [CostAmount] >= 0
                """);
            table.HasCheckConstraint("CK_SaleInvoiceLines_Policies", "[ReturnDays] >= 0 AND [ExchangeDays] >= 0 AND [WarrantyDays] >= 0");
        });

        builder.Property(line => line.ProductNameSnapshot).HasMaxLength(200);
        builder.Property(line => line.VariantLabelSnapshot).HasMaxLength(300);
        builder.Property(line => line.CodeSnapshot).HasMaxLength(100);
        builder.Property(line => line.PolicyNotes).HasMaxLength(500);
        builder.Property(line => line.BelowMinimumReason).HasMaxLength(300);
        builder.Property(line => line.NegativeStockReason).HasMaxLength(300);
        builder.Property(line => line.CostAmount).HasPrecision(18, 4);

        builder.HasIndex(line => new { line.InvoiceId, line.LineNo }).IsUnique();
        builder.HasIndex(line => new { line.VariantId, line.InvoiceId });
        builder.HasIndex(line => line.CodeSnapshot);

        builder.HasOne(line => line.Invoice).WithMany(invoice => invoice.Lines)
            .HasForeignKey(line => line.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(line => line.Variant).WithMany()
            .HasForeignKey(line => line.VariantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany<ProductUnit>().WithOne()
            .HasForeignKey(unit => unit.SaleLineId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<SaleLineUnit> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_SaleLineUnits_Amounts", "[NetAmount] >= 0 AND [UnitCost] >= 0");
            table.HasCheckConstraint("CK_SaleLineUnits_Condition", "[ConditionSnapshot] IN (1, 2)");
        });

        builder.Property(unit => unit.Serial1Snapshot).HasMaxLength(40);
        builder.Property(unit => unit.Serial2Snapshot).HasMaxLength(40);
        builder.Property(unit => unit.UnitCost).HasPrecision(18, 4);

        builder.HasIndex(unit => new { unit.SaleLineId, unit.ProductUnitId }).IsUnique();
        builder.HasIndex(unit => new { unit.ProductUnitId, unit.SaleLineId });

        builder.HasOne(unit => unit.SaleLine).WithMany(line => line.Units)
            .HasForeignKey(unit => unit.SaleLineId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(unit => unit.ProductUnit).WithMany()
            .HasForeignKey(unit => unit.ProductUnitId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<SaleReturn> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_SaleReturns_Amounts", "[GoodsRefund] >= 0 AND [DeliveryFeeRefund] >= 0 AND [TotalCredit] = [GoodsRefund] + [DeliveryFeeRefund]");
            table.HasCheckConstraint("CK_SaleReturns_DeliveryReason", "[DeliveryFeeRefund] = 0 OR [DeliveryRefundReason] IS NOT NULL");
        });

        builder.Property(ret => ret.Number).HasMaxLength(20);
        builder.Property(ret => ret.DeliveryRefundReason).HasMaxLength(300);
        builder.Property(ret => ret.Reason).HasMaxLength(300);

        builder.HasIndex(ret => new { ret.BranchId, ret.Number }).IsUnique();
        builder.HasIndex(ret => new { ret.BranchId, ret.PostedAtUtc, ret.Id });
        builder.HasIndex(ret => ret.OriginalInvoiceId).IsUnique().HasFilter("[DeliveryFeeRefund] > 0");

        builder.HasOne(ret => ret.Branch).WithMany()
            .HasForeignKey(ret => ret.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(ret => ret.PostedBy).WithMany()
            .HasForeignKey(ret => ret.PostedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(ret => ret.Shift).WithMany()
            .HasForeignKey(ret => new { ret.ShiftId, ret.BranchId })
            .HasPrincipalKey(shift => new { shift.Id, shift.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(ret => ret.OriginalInvoice).WithMany()
            .HasForeignKey(ret => new { ret.OriginalInvoiceId, ret.BranchId })
            .HasPrincipalKey(source => new { source.Id, source.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(ret => ret.Customer).WithMany()
            .HasForeignKey(ret => ret.CustomerId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<SaleReturnLine> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_SaleReturnLines_Amounts", "[Quantity] > 0 AND [NetRefund] >= 0 AND [ReversedCost] >= 0");
            table.HasCheckConstraint("CK_SaleReturnLines_Disposition", "[Disposition] IN (1, 2)");
        });

        builder.Property(line => line.Reason).HasMaxLength(300);
        builder.Property(line => line.ConditionNotes).HasMaxLength(500);
        builder.Property(line => line.ReversedCost).HasPrecision(18, 4);

        builder.HasIndex(line => line.OriginalSaleLineId);

        builder.HasOne(line => line.Return).WithMany(ret => ret.Lines)
            .HasForeignKey(line => new { line.ReturnId, line.OriginalInvoiceId })
            .HasPrincipalKey(ret => new { ret.Id, ret.OriginalInvoiceId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(line => line.OriginalSaleLine).WithMany()
            .HasForeignKey(line => new { line.OriginalSaleLineId, line.OriginalInvoiceId })
            .HasPrincipalKey(source => new { source.Id, source.InvoiceId }).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<SaleReturnUnit> builder)
    {
        builder.HasKey(unit => new { unit.ReturnLineId, unit.SaleLineUnitId });

        builder.HasIndex(unit => unit.SaleLineUnitId).IsUnique();

        builder.HasOne(unit => unit.ReturnLine).WithMany(line => line.Units)
            .HasForeignKey(unit => new { unit.ReturnLineId, unit.OriginalSaleLineId })
            .HasPrincipalKey(line => new { line.Id, line.OriginalSaleLineId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(unit => unit.SaleLineUnit).WithMany()
            .HasForeignKey(unit => new { unit.SaleLineUnitId, unit.OriginalSaleLineId })
            .HasPrincipalKey(unit => new { unit.Id, unit.SaleLineId }).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<Exchange> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_Exchanges_Offset", "[OffsetAmount] >= 0");
        });

        builder.Property(exchange => exchange.Number).HasMaxLength(20);
        builder.Property(exchange => exchange.Reason).HasMaxLength(300);

        builder.HasIndex(exchange => new { exchange.BranchId, exchange.Number }).IsUnique();
        builder.HasIndex(exchange => new { exchange.BranchId, exchange.PostedAtUtc, exchange.Id });
        builder.HasIndex(exchange => exchange.ReturnId).IsUnique();
        builder.HasIndex(exchange => exchange.ReplacementInvoiceId).IsUnique();

        builder.HasOne(exchange => exchange.Branch).WithMany()
            .HasForeignKey(exchange => exchange.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(exchange => exchange.PostedBy).WithMany()
            .HasForeignKey(exchange => exchange.PostedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(exchange => exchange.Shift).WithMany()
            .HasForeignKey(exchange => new { exchange.ShiftId, exchange.BranchId })
            .HasPrincipalKey(shift => new { shift.Id, shift.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(exchange => exchange.Return).WithMany()
            .HasForeignKey(exchange => new { exchange.ReturnId, exchange.BranchId, exchange.ShiftId })
            .HasPrincipalKey(source => new { source.Id, source.BranchId, source.ShiftId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(exchange => exchange.ReplacementInvoice).WithMany()
            .HasForeignKey(exchange => new { exchange.ReplacementInvoiceId, exchange.BranchId, exchange.ShiftId })
            .HasPrincipalKey(source => new { source.Id, source.BranchId, source.ShiftId }).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<SaleCancellation> builder)
    {
        builder.Property(cancellation => cancellation.Reason).HasMaxLength(300);

        builder.HasIndex(cancellation => cancellation.SaleInvoiceId).IsUnique();

        builder.HasOne(cancellation => cancellation.SaleInvoice).WithMany()
            .HasForeignKey(cancellation => new { cancellation.SaleInvoiceId, cancellation.BranchId, cancellation.ShiftId })
            .HasPrincipalKey(source => new { source.Id, source.BranchId, source.ShiftId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(cancellation => cancellation.Branch).WithMany()
            .HasForeignKey(cancellation => cancellation.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(cancellation => cancellation.Shift).WithMany()
            .HasForeignKey(cancellation => new { cancellation.ShiftId, cancellation.BranchId })
            .HasPrincipalKey(shift => new { shift.Id, shift.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(cancellation => cancellation.CancelledBy).WithMany()
            .HasForeignKey(cancellation => cancellation.CancelledById).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<DamagedStockLevel> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_DamagedStockLevels_Inventory", "[Quantity] >= 0 AND [CarryingCost] >= 0 AND ([Quantity] > 0 OR [CarryingCost] = 0)");
        });

        builder.HasKey(level => new { level.VariantId, level.BranchId });
        builder.Property(level => level.RowVersion).IsRowVersion();
        builder.Property(level => level.CarryingCost).HasPrecision(18, 4);

        builder.HasOne(level => level.Variant).WithMany()
            .HasForeignKey(level => level.VariantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(level => level.Branch).WithMany()
            .HasForeignKey(level => level.BranchId).OnDelete(DeleteBehavior.Restrict);
    }
}
