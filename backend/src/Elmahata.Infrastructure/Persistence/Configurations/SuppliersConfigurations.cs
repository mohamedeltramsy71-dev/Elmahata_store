using Elmahata.Domain.Payments;
using Elmahata.Domain.Suppliers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class SuppliersConfigurations :
    IEntityTypeConfiguration<Supplier>,
    IEntityTypeConfiguration<SupplierIdentity>,
    IEntityTypeConfiguration<SupplierBranchBalance>,
    IEntityTypeConfiguration<SupplierEntry>,
    IEntityTypeConfiguration<PaymentMethod>
{
    public void Configure(EntityTypeBuilder<Supplier> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_Suppliers_Kind", "[Kind] BETWEEN 1 AND 2"));

        builder.Property(supplier => supplier.Name).HasMaxLength(150);
        builder.Property(supplier => supplier.Phone).HasMaxLength(20);
        builder.Property(supplier => supplier.Address).HasMaxLength(300);
        builder.Property(supplier => supplier.Notes).HasMaxLength(500);

        builder.HasIndex(supplier => supplier.Name)
            .IsUnique()
            .HasFilter("[Kind] = 1 AND [IsDeleted] = 0");

        builder.HasIndex(supplier => supplier.Phone)
            .IsUnique()
            .HasFilter("[Kind] = 2 AND [IsDeleted] = 0 AND [Phone] IS NOT NULL");
    }

    public void Configure(EntityTypeBuilder<SupplierIdentity> builder)
    {
        builder.HasKey(identity => identity.SupplierId);

        builder.Property(identity => identity.NationalIdEncrypted).HasMaxLength(500);
        builder.Property(identity => identity.NationalIdHash).HasMaxLength(64);
        builder.Property(identity => identity.NationalIdLast4).HasMaxLength(4);
        builder.Property(identity => identity.FrontImageContentType).HasMaxLength(50);
        builder.Property(identity => identity.BackImageContentType).HasMaxLength(50);

        builder.HasIndex(identity => identity.NationalIdHash).IsUnique();

        builder.HasOne(identity => identity.Supplier)
            .WithOne(supplier => supplier.Identity)
            .HasForeignKey<SupplierIdentity>(identity => identity.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<SupplierBranchBalance> builder)
    {
        builder.HasKey(balance => new { balance.SupplierId, balance.BranchId });
        builder.Property(balance => balance.RowVersion).IsRowVersion();

        builder.HasOne(balance => balance.Supplier)
            .WithMany(supplier => supplier.BranchBalances)
            .HasForeignKey(balance => balance.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(balance => balance.Branch)
            .WithMany()
            .HasForeignKey(balance => balance.BranchId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<SupplierEntry> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_SupplierEntries_Type", "[Type] BETWEEN 1 AND 8");
            table.HasCheckConstraint("CK_SupplierEntries_Amount", "[Amount] <> 0");
        });

        builder.Property(entry => entry.Reason).HasMaxLength(300);

        builder.HasIndex(entry => new { entry.BranchId, entry.SupplierId, entry.Id });
        builder.HasIndex(entry => new { entry.SourceType, entry.SourceId });

        builder.HasOne(entry => entry.Supplier)
            .WithMany()
            .HasForeignKey(entry => entry.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(entry => entry.Branch)
            .WithMany()
            .HasForeignKey(entry => entry.BranchId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(entry => entry.ReversalOfEntry)
            .WithMany()
            .HasForeignKey(entry => entry.ReversalOfEntryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(entry => entry.CreatedBy)
            .WithMany()
            .HasForeignKey(entry => entry.CreatedById)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<PaymentMethod> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_PaymentMethods_Kind", "[Kind] BETWEEN 1 AND 3"));

        builder.Property(method => method.Name).HasMaxLength(60);
        builder.HasIndex(method => method.Name).IsUnique();
    }
}
