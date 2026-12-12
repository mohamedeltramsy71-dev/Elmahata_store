using Elmahata.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class InventoryConfigurations :
    IEntityTypeConfiguration<StockLevel>,
    IEntityTypeConfiguration<StorageLevel>,
    IEntityTypeConfiguration<VariantBranchCost>,
    IEntityTypeConfiguration<VariantCost>,
    IEntityTypeConfiguration<StockMovement>,
    IEntityTypeConfiguration<ProductUnit>,
    IEntityTypeConfiguration<StockCount>,
    IEntityTypeConfiguration<StockCountLine>,
    IEntityTypeConfiguration<StockCountUnit>
{
    private const string LocationCheck = "[Location] BETWEEN 1 AND 2";

    public void Configure(EntityTypeBuilder<StockLevel> builder)
    {
        // The quantity itself may be negative, after a sale by the owner beyond the stock.
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_StockLevels_ReservedQuantity", "[ReservedQuantity] >= 0");
            table.HasCheckConstraint(
                "CK_StockLevels_ReservedWithinQuantity",
                "[ReservedQuantity] = 0 OR [ReservedQuantity] <= [Quantity]");
        });

        builder.HasKey(level => new { level.VariantId, level.BranchId });
        builder.Property(level => level.RowVersion).IsRowVersion();

        builder.HasOne(level => level.Variant)
            .WithMany()
            .HasForeignKey(level => level.VariantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(level => level.Branch)
            .WithMany()
            .HasForeignKey(level => level.BranchId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<StorageLevel> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_StorageLevels_Quantity", "[Quantity] >= 0"));

        builder.HasKey(level => new { level.VariantId, level.BranchId });
        builder.Property(level => level.RowVersion).IsRowVersion();

        builder.HasOne(level => level.Variant)
            .WithMany()
            .HasForeignKey(level => level.VariantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(level => level.Branch)
            .WithMany()
            .HasForeignKey(level => level.BranchId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<VariantBranchCost> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint(
            "CK_VariantBranchCosts_AverageCost",
            "[AverageCost] >= 0"));

        builder.HasKey(cost => new { cost.VariantId, cost.BranchId });
        builder.Property(cost => cost.AverageCost).HasPrecision(18, 4);
        builder.Property(cost => cost.RowVersion).IsRowVersion();

        builder.HasOne(cost => cost.Variant)
            .WithMany()
            .HasForeignKey(cost => cost.VariantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(cost => cost.Branch)
            .WithMany()
            .HasForeignKey(cost => cost.BranchId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<VariantCost> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint(
            "CK_VariantCosts_AverageCost",
            "[AverageCost] >= 0"));

        builder.HasKey(cost => cost.VariantId);
        builder.Property(cost => cost.AverageCost).HasPrecision(18, 4);
        builder.Property(cost => cost.RowVersion).IsRowVersion();

        builder.HasOne(cost => cost.Variant)
            .WithOne()
            .HasForeignKey<VariantCost>(cost => cost.VariantId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<StockMovement> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_StockMovements_Location", "[Location] IN (1, 2) OR ([Location] = 3 AND [Type] = 4 AND [QuantityChange] > 0)");
            table.HasCheckConstraint("CK_StockMovements_Type", "[Type] BETWEEN 1 AND 11");
            table.HasCheckConstraint("CK_StockMovements_QuantityChange", "[QuantityChange] <> 0");
            table.HasCheckConstraint("CK_StockMovements_UnitCost", "[UnitCost] >= 0");
        });

        builder.Property(movement => movement.UnitCost).HasPrecision(18, 4);
        builder.Property(movement => movement.Reason).HasMaxLength(300);

        builder.HasIndex(movement => new { movement.VariantId, movement.CreatedAtUtc });
        builder.HasIndex(movement => new { movement.SourceType, movement.SourceId });
        builder.HasIndex(movement => new { movement.BranchId, movement.CreatedAtUtc });

        builder.HasOne(movement => movement.Variant)
            .WithMany()
            .HasForeignKey(movement => movement.VariantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(movement => movement.Branch)
            .WithMany()
            .HasForeignKey(movement => movement.BranchId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(movement => movement.ProductUnit)
            .WithMany()
            .HasForeignKey(movement => movement.ProductUnitId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(movement => movement.Shift)
            .WithMany()
            .HasForeignKey(movement => movement.ShiftId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(movement => movement.ImportBatch)
            .WithMany()
            .HasForeignKey(movement => movement.ImportBatchId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(movement => movement.CreatedBy)
            .WithMany()
            .HasForeignKey(movement => movement.CreatedById)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<ProductUnit> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_ProductUnits_Location", "[Location] IN (1, 2) OR ([Location] = 3 AND [Status] = 4)");
            table.HasCheckConstraint("CK_ProductUnits_Condition", "[Condition] BETWEEN 1 AND 2");
            table.HasCheckConstraint("CK_ProductUnits_Status", "[Status] BETWEEN 1 AND 5");
            table.HasCheckConstraint("CK_ProductUnits_UnitCost", "[UnitCost] >= 0");
        });

        builder.Property(unit => unit.Serial1).HasMaxLength(40);
        builder.Property(unit => unit.Serial2).HasMaxLength(40);
        builder.Property(unit => unit.UnitCost).HasPrecision(18, 4);
        builder.Property(unit => unit.ConditionNotes).HasMaxLength(500);

        builder.HasIndex(unit => unit.Serial1).IsUnique();
        builder.HasIndex(unit => unit.Serial2).IsUnique().HasFilter("[Serial2] IS NOT NULL");

        builder.HasOne(unit => unit.Variant)
            .WithMany()
            .HasForeignKey(unit => unit.VariantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(unit => unit.Branch)
            .WithMany()
            .HasForeignKey(unit => unit.BranchId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<StockCount> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_StockCounts_Location", LocationCheck);
            table.HasCheckConstraint("CK_StockCounts_Scope", "[Scope] BETWEEN 1 AND 3");
            table.HasCheckConstraint("CK_StockCounts_Status", "[Status] BETWEEN 1 AND 3");
        });

        builder.Property(count => count.Number).HasMaxLength(20);
        builder.Property(count => count.Notes).HasMaxLength(500);

        // One open count per branch and location.
        builder.HasIndex(count => new { count.BranchId, count.Location })
            .IsUnique()
            .HasFilter("[Status] = 1");

        builder.HasOne(count => count.Branch)
            .WithMany()
            .HasForeignKey(count => count.BranchId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(count => count.Category)
            .WithMany()
            .HasForeignKey(count => count.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<StockCountLine> builder)
    {
        builder.Property(line => line.Reason).HasMaxLength(300);

        builder.HasIndex(line => new { line.StockCountId, line.VariantId }).IsUnique();

        // Used to find out quickly whether a variant is frozen.
        builder.HasIndex(line => new { line.VariantId, line.StockCountId });

        builder.HasOne(line => line.StockCount)
            .WithMany(count => count.Lines)
            .HasForeignKey(line => line.StockCountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(line => line.Variant)
            .WithMany()
            .HasForeignKey(line => line.VariantId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<StockCountUnit> builder)
    {
        builder.HasKey(scan => new { scan.StockCountLineId, scan.ProductUnitId });

        builder.HasOne(scan => scan.StockCountLine)
            .WithMany(line => line.Units)
            .HasForeignKey(scan => scan.StockCountLineId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(scan => scan.ProductUnit)
            .WithMany()
            .HasForeignKey(scan => scan.ProductUnitId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
