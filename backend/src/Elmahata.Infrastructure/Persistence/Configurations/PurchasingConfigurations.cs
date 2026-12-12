using Elmahata.Domain.Inventory;
using Elmahata.Domain.Purchasing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class PurchasingConfigurations :
    IEntityTypeConfiguration<PurchaseInvoice>,
    IEntityTypeConfiguration<PurchaseInvoiceLine>,
    IEntityTypeConfiguration<PurchaseReturn>,
    IEntityTypeConfiguration<PurchaseReturnLine>,
    IEntityTypeConfiguration<PurchaseReturnUnit>,
    IEntityTypeConfiguration<SupplierPayment>
{
    private const string LocationCheck = "[Location] BETWEEN 1 AND 2";

    public void Configure(EntityTypeBuilder<PurchaseInvoice> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_PurchaseInvoices_Status", "[Status] BETWEEN 1 AND 2");
            table.HasCheckConstraint("CK_PurchaseInvoices_Total", "[Total] >= 0");
            table.HasCheckConstraint(
                "CK_PurchaseInvoices_PaidAtCreation",
                "[PaidAtCreation] >= 0 AND [PaidAtCreation] <= [Total]");
        });

        builder.Property(invoice => invoice.Number).HasMaxLength(20);
        builder.Property(invoice => invoice.SupplierInvoiceNo).HasMaxLength(50);
        builder.Property(invoice => invoice.CancelReason).HasMaxLength(300);
        builder.Property(invoice => invoice.Notes).HasMaxLength(500);

        builder.HasIndex(invoice => new { invoice.BranchId, invoice.Number }).IsUnique();
        builder.HasIndex(invoice => new { invoice.BranchId, invoice.SupplierId, invoice.SupplierInvoiceNo })
            .IsUnique()
            .HasFilter("[SupplierInvoiceNo] IS NOT NULL AND [Status] = 1");
        builder.HasIndex(invoice => new { invoice.SupplierId, invoice.InvoiceDateUtc });
        builder.HasIndex(invoice => new { invoice.BranchId, invoice.InvoiceDateUtc });

        builder.HasOne(invoice => invoice.Branch)
            .WithMany()
            .HasForeignKey(invoice => invoice.BranchId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(invoice => invoice.Supplier)
            .WithMany()
            .HasForeignKey(invoice => invoice.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(invoice => invoice.PaymentMethod)
            .WithMany()
            .HasForeignKey(invoice => invoice.PaymentMethodId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(invoice => invoice.SupplierPayment)
            .WithMany()
            .HasForeignKey(invoice => invoice.SupplierPaymentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(invoice => invoice.CancelledBy)
            .WithMany()
            .HasForeignKey(invoice => invoice.CancelledById)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<PurchaseInvoiceLine> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_PurchaseInvoiceLines_Location", LocationCheck);
            table.HasCheckConstraint("CK_PurchaseInvoiceLines_Quantity", "[Quantity] > 0");
            table.HasCheckConstraint("CK_PurchaseInvoiceLines_UnitCost", "[UnitCost] > 0");
            table.HasCheckConstraint(
                "CK_PurchaseInvoiceLines_ReturnedQuantity",
                "[ReturnedQuantity] >= 0 AND [ReturnedQuantity] <= [Quantity]");
        });

        builder.Property(line => line.UnitCost).HasPrecision(18, 4);
        builder.Property(line => line.Notes).HasMaxLength(300);
        builder.Property(line => line.RowVersion).IsRowVersion();

        builder.HasOne(line => line.PurchaseInvoice)
            .WithMany(invoice => invoice.Lines)
            .HasForeignKey(line => line.PurchaseInvoiceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(line => line.Variant)
            .WithMany()
            .HasForeignKey(line => line.VariantId)
            .OnDelete(DeleteBehavior.Restrict);

        // Link ProductUnit.PurchaseLineId now that PurchaseInvoiceLines exists.
        builder.HasMany<ProductUnit>()
            .WithOne()
            .HasForeignKey(unit => unit.PurchaseLineId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<PurchaseReturn> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_PurchaseReturns_Total", "[Total] >= 0"));

        builder.Property(ret => ret.Number).HasMaxLength(20);
        builder.Property(ret => ret.Reason).HasMaxLength(300);

        builder.HasIndex(ret => new { ret.BranchId, ret.Number }).IsUnique();

        builder.HasOne(ret => ret.Branch)
            .WithMany()
            .HasForeignKey(ret => ret.BranchId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(ret => ret.PurchaseInvoice)
            .WithMany()
            .HasForeignKey(ret => ret.PurchaseInvoiceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(ret => ret.Supplier)
            .WithMany()
            .HasForeignKey(ret => ret.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(ret => ret.RefundPayment)
            .WithMany()
            .HasForeignKey(ret => ret.RefundPaymentId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<PurchaseReturnLine> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_PurchaseReturnLines_Location", LocationCheck);
            table.HasCheckConstraint("CK_PurchaseReturnLines_Quantity", "[Quantity] > 0");
            table.HasCheckConstraint("CK_PurchaseReturnLines_UnitCost", "[UnitCost] > 0");
        });

        builder.Property(line => line.UnitCost).HasPrecision(18, 4);

        builder.HasOne(line => line.PurchaseReturn)
            .WithMany(ret => ret.Lines)
            .HasForeignKey(line => line.PurchaseReturnId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(line => line.PurchaseInvoiceLine)
            .WithMany()
            .HasForeignKey(line => line.PurchaseInvoiceLineId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(line => line.Variant)
            .WithMany()
            .HasForeignKey(line => line.VariantId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<PurchaseReturnUnit> builder)
    {
        builder.HasKey(unit => new { unit.PurchaseReturnLineId, unit.ProductUnitId });

        builder.HasOne(unit => unit.PurchaseReturnLine)
            .WithMany(line => line.Units)
            .HasForeignKey(unit => unit.PurchaseReturnLineId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(unit => unit.ProductUnit)
            .WithMany()
            .HasForeignKey(unit => unit.ProductUnitId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<SupplierPayment> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_SupplierPayments_Direction", "[Direction] BETWEEN 1 AND 2");
            table.HasCheckConstraint("CK_SupplierPayments_Status", "[Status] BETWEEN 1 AND 2");
            table.HasCheckConstraint("CK_SupplierPayments_Amount", "[Amount] > 0");
            table.HasCheckConstraint("CK_SupplierPayments_MethodKindSnapshot", "[PaymentMethodKindSnapshot] BETWEEN 1 AND 3");
        });

        builder.Property(payment => payment.Number).HasMaxLength(20);
        builder.Property(payment => payment.Reference).HasMaxLength(100);
        builder.Property(payment => payment.Notes).HasMaxLength(300);
        builder.Property(payment => payment.VoidReason).HasMaxLength(300);

        builder.HasIndex(payment => new { payment.BranchId, payment.Number }).IsUnique();

        builder.HasOne(payment => payment.Branch)
            .WithMany()
            .HasForeignKey(payment => payment.BranchId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(payment => payment.Supplier)
            .WithMany()
            .HasForeignKey(payment => payment.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(payment => payment.PaymentMethod)
            .WithMany()
            .HasForeignKey(payment => payment.PaymentMethodId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(payment => payment.Shift)
            .WithMany()
            .HasForeignKey(payment => payment.ShiftId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(payment => payment.PurchaseInvoice)
            .WithMany()
            .HasForeignKey(payment => payment.PurchaseInvoiceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(payment => payment.PurchaseReturn)
            .WithMany()
            .HasForeignKey(payment => payment.PurchaseReturnId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(payment => payment.VoidedBy)
            .WithMany()
            .HasForeignKey(payment => payment.VoidedById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
