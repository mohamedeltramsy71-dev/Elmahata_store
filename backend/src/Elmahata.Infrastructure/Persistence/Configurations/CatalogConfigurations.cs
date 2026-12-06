using Elmahata.Domain.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class CatalogConfigurations :
    IEntityTypeConfiguration<Category>,
    IEntityTypeConfiguration<Brand>,
    IEntityTypeConfiguration<Product>,
    IEntityTypeConfiguration<ProductOption>,
    IEntityTypeConfiguration<VariantAttribute>,
    IEntityTypeConfiguration<VariantAttributeValue>,
    IEntityTypeConfiguration<ProductVariant>,
    IEntityTypeConfiguration<ProductVariantValue>,
    IEntityTypeConfiguration<ProductCode>
{
    // A deleted row frees its name, so it can be added again.
    private const string NotDeletedFilter = "[IsDeleted] = 0";

    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.Property(category => category.Name).HasMaxLength(100);
        builder.Property(category => category.Path).HasMaxLength(200);

        builder.HasIndex(category => category.Path);

        // The filter also keeps the names of the root categories unique.
        builder.HasIndex(category => new { category.ParentId, category.Name })
            .IsUnique()
            .HasFilter(NotDeletedFilter);

        builder.HasOne(category => category.Parent)
            .WithMany()
            .HasForeignKey(category => category.ParentId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<Brand> builder)
    {
        builder.Property(brand => brand.Name).HasMaxLength(100);

        builder.HasIndex(brand => brand.Name).IsUnique().HasFilter(NotDeletedFilter);
    }

    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_Products_ReturnDays", "[ReturnDays] >= 0");
            table.HasCheckConstraint("CK_Products_ExchangeDays", "[ExchangeDays] >= 0");
            table.HasCheckConstraint("CK_Products_WarrantyDays", "[WarrantyDays] >= 0");
        });

        builder.Property(product => product.Name).HasMaxLength(200);
        builder.Property(product => product.SearchText).HasMaxLength(500);
        builder.Property(product => product.Description).HasMaxLength(1000);
        builder.Property(product => product.PolicyNotes).HasMaxLength(500);

        builder.HasIndex(product => product.SearchText);

        builder.HasOne(product => product.Category)
            .WithMany()
            .HasForeignKey(product => product.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(product => product.Brand)
            .WithMany()
            .HasForeignKey(product => product.BrandId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<ProductOption> builder)
    {
        builder.HasKey(option => new { option.ProductId, option.AttributeId });

        builder.HasOne(option => option.Product)
            .WithMany(product => product.Options)
            .HasForeignKey(option => option.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(option => option.Attribute)
            .WithMany()
            .HasForeignKey(option => option.AttributeId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<VariantAttribute> builder)
    {
        builder.Property(attribute => attribute.Name).HasMaxLength(50);

        builder.HasIndex(attribute => attribute.Name).IsUnique();
    }

    public void Configure(EntityTypeBuilder<VariantAttributeValue> builder)
    {
        builder.Property(value => value.Value).HasMaxLength(100);
        builder.Property(value => value.SearchText).HasMaxLength(200);

        builder.HasIndex(value => new { value.AttributeId, value.Value }).IsUnique();

        builder.HasOne(value => value.Attribute)
            .WithMany(attribute => attribute.Values)
            .HasForeignKey(value => value.AttributeId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<ProductVariant> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_ProductVariants_SalePrice", "[SalePrice] >= 0");
            table.HasCheckConstraint(
                "CK_ProductVariants_MinSalePrice",
                "[MinSalePrice] >= 0 AND [MinSalePrice] <= [SalePrice]");
            table.HasCheckConstraint("CK_ProductVariants_WebPrice", "[WebPrice] >= 0");
            table.HasCheckConstraint("CK_ProductVariants_LastPurchaseCost", "[LastPurchaseCost] >= 0");
            table.HasCheckConstraint("CK_ProductVariants_ReorderLevel", "[ReorderLevel] >= 0");
        });

        builder.Property(variant => variant.AttributesKey).HasMaxLength(150);
        builder.Property(variant => variant.DisplayName).HasMaxLength(300);
        builder.Property(variant => variant.SearchText).HasMaxLength(600);
        builder.Property(variant => variant.LastPurchaseCost).HasPrecision(18, 4);

        builder.HasIndex(variant => new { variant.ProductId, variant.AttributesKey })
            .IsUnique()
            .HasFilter(NotDeletedFilter);

        // One default variant per product.
        builder.HasIndex(variant => variant.ProductId)
            .IsUnique()
            .HasFilter($"[IsDefault] = 1 AND {NotDeletedFilter}");

        builder.HasOne(variant => variant.Product)
            .WithMany(product => product.Variants)
            .HasForeignKey(variant => variant.ProductId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<ProductVariantValue> builder)
    {
        // One value for each attribute of a variant.
        builder.HasKey(link => new { link.VariantId, link.AttributeId });

        builder.HasOne(link => link.Variant)
            .WithMany(variant => variant.Values)
            .HasForeignKey(link => link.VariantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(link => link.Attribute)
            .WithMany()
            .HasForeignKey(link => link.AttributeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(link => link.Value)
            .WithMany()
            .HasForeignKey(link => link.ValueId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<ProductCode> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint(
            "CK_ProductCodes_CodeType",
            "[CodeType] BETWEEN 1 AND 4"));

        builder.Property(code => code.Code).HasMaxLength(100);

        // Inactive codes count too: a code is never used again.
        builder.HasIndex(code => code.Code).IsUnique();

        // All codes of a variant are read together.
        builder.HasIndex(code => code.VariantId, "IX_ProductCodes_VariantId");

        // One active primary code per variant.
        builder.HasIndex(code => code.VariantId, "UX_ProductCodes_Primary")
            .IsUnique()
            .HasFilter("[IsPrimary] = 1 AND [IsActive] = 1");

        builder.HasOne(code => code.Variant)
            .WithMany(variant => variant.Codes)
            .HasForeignKey(code => code.VariantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
