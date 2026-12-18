using Elmahata.Domain.Branches;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Promotions;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class ShippingConfigurations :
    IEntityTypeConfiguration<ShippingCompany>,
    IEntityTypeConfiguration<Governorate>,
    IEntityTypeConfiguration<ShippingRate>,
    IEntityTypeConfiguration<ShippingOrder>,
    IEntityTypeConfiguration<ShippingEvent>,
    IEntityTypeConfiguration<ShipmentReturn>,
    IEntityTypeConfiguration<ShipmentReturnLine>,
    IEntityTypeConfiguration<ShippingCustomerEffect>
{
    public void Configure(EntityTypeBuilder<ShippingCompany> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_ShippingCompanies_Name",
            "LEN([Name]) > 0 AND LEN([NormalizedName]) > 0"));
        builder.Property(x => x.Name).HasMaxLength(160);
        builder.Property(x => x.NormalizedName).HasMaxLength(160);
        builder.Property(x => x.Phone).HasMaxLength(30);
        builder.Property(x => x.ContactName).HasMaxLength(160);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => x.NormalizedName).IsUnique();
    }

    public void Configure(EntityTypeBuilder<Governorate> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_Governorates_Name",
            "LEN([Code]) > 0 AND LEN([NameAr]) > 0"));
        builder.Property(x => x.Code).HasMaxLength(20);
        builder.Property(x => x.NameAr).HasMaxLength(100);
        builder.HasIndex(x => x.Code).IsUnique();
    }

    public void Configure(EntityTypeBuilder<ShippingRate> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_ShippingRates_AmountPeriod",
            "[Amount] >= 0 AND ([EffectiveToUtc] IS NULL OR [EffectiveToUtc] > [EffectiveFromUtc])"));
        builder.HasIndex(x => new { x.CompanyId, x.GovernorateId, x.EffectiveFromUtc }).IsUnique();
        builder.HasIndex(x => new { x.CompanyId, x.GovernorateId }).IsUnique().HasFilter("[EffectiveToUtc] IS NULL");
        builder.HasOne<ShippingCompany>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Governorate>().WithMany().HasForeignKey(x => x.GovernorateId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<ShippingOrder> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_ShippingOrders_Source", """
                ([SourceKind] = 1 AND [SaleInvoiceId] IS NOT NULL AND [WebOrderKey] IS NULL AND [PriceDocumentId] IS NULL)
                OR ([SourceKind] = 2 AND [SaleInvoiceId] IS NULL AND [WebOrderKey] IS NOT NULL
                    AND [WebOrderKey] <> '00000000-0000-0000-0000-000000000000' AND [PriceDocumentId] IS NOT NULL)
                """);
            table.HasCheckConstraint("CK_ShippingOrders_Amounts", """
                [GoodsNet] >= 0 AND [DeliveryFee] >= 0 AND [PaidAtDispatch] >= 0 AND [CreditOffset] >= 0
                AND [Total] = [GoodsNet] + [DeliveryFee] AND [CodExpected] >= 0
                AND [CodExpected] = [Total] - [PaidAtDispatch] - [CreditOffset]
                """);
            table.HasCheckConstraint("CK_ShippingOrders_Status", """
                [Status] BETWEEN 1 AND 7
                AND (([Status] = 3 AND [DeliveredAtUtc] IS NOT NULL AND [CodCollected] IS NOT NULL
                        AND [CodCollected] = [CodExpected])
                    OR ([Status] <> 3 AND [DeliveredAtUtc] IS NULL AND [CodCollected] IS NULL))
                """);
            table.HasCheckConstraint("CK_ShippingOrders_Receipt", """
                LEN([Number]) > 0 AND LEN([RecipientName]) > 0 AND LEN([RecipientPhone]) > 0
                AND LEN([Address]) > 0 AND LEN([City]) > 0 AND LEN([GovernorateSnapshot]) > 0
                AND LEN([CompanyNameSnapshot]) > 0 AND ([TrackingNo] IS NULL OR LEN([TrackingNo]) > 0)
                """);
        });
        builder.Property(x => x.Number).HasMaxLength(40);
        builder.Property(x => x.CompanyNameSnapshot).HasMaxLength(160);
        builder.Property(x => x.GovernorateSnapshot).HasMaxLength(100);
        builder.Property(x => x.City).HasMaxLength(120);
        builder.Property(x => x.Address).HasMaxLength(500);
        builder.Property(x => x.PostalCode).HasMaxLength(20);
        builder.Property(x => x.RecipientName).HasMaxLength(200);
        builder.Property(x => x.RecipientPhone).HasMaxLength(30);
        builder.Property(x => x.TrackingNo).HasMaxLength(100);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => new { x.BranchId, x.Number }).IsUnique();
        builder.HasIndex(x => x.SaleInvoiceId).IsUnique().HasFilter("[SaleInvoiceId] IS NOT NULL");
        builder.HasIndex(x => x.WebOrderKey).IsUnique().HasFilter("[WebOrderKey] IS NOT NULL");
        builder.HasIndex(x => x.PriceDocumentId).IsUnique().HasFilter("[PriceDocumentId] IS NOT NULL");
        builder.HasIndex(x => new { x.CompanyId, x.TrackingNo }).IsUnique().HasFilter("[TrackingNo] IS NOT NULL");
        builder.HasIndex(x => new { x.BranchId, x.CompanyId, x.Status, x.CreatedAtUtc });

        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ShippingRate>().WithMany().HasForeignKey(x => new { x.RateId, x.CompanyId, x.GovernorateId })
            .HasPrincipalKey(x => new { x.Id, x.CompanyId, x.GovernorateId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SaleInvoice>().WithMany().HasForeignKey(x => new { x.SaleInvoiceId, x.BranchId })
            .HasPrincipalKey(x => new { x.Id, x.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PriceDocument>().WithMany().HasForeignKey(x => new { x.PriceDocumentId, x.BranchId })
            .HasPrincipalKey(x => new { x.Id, x.BranchId }).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<ShippingEvent> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_ShippingEvents_Transition", """
            LEN([EventKey]) > 0 AND
            (([EventType] = 1 AND [FromStatus] = 0 AND [ToStatus] = 1)
             OR ([EventType] = 2 AND [FromStatus] = 1 AND [ToStatus] = 2)
             OR ([EventType] = 3 AND [FromStatus] = 1 AND [ToStatus] = 7)
             OR ([EventType] = 4 AND [FromStatus] = 2 AND [ToStatus] = 3)
             OR ([EventType] = 5 AND [FromStatus] = 2 AND [ToStatus] = 4)
             OR ([EventType] = 6 AND [FromStatus] = 4 AND [ToStatus] = 5)
             OR ([EventType] = 7 AND [FromStatus] = 5 AND [ToStatus] = 6)
             OR ([EventType] = 8 AND [FromStatus] = 2 AND [ToStatus] = 2)
             OR ([EventType] = 9 AND [FromStatus] IN (4, 5) AND [FromStatus] = [ToStatus]))
            """));
        builder.Property(x => x.EventKey).HasMaxLength(100);
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.Property(x => x.ExternalReference).HasMaxLength(200);
        builder.HasIndex(x => new { x.ShippingOrderId, x.EventKey }).IsUnique();
        builder.HasIndex(x => new { x.ShippingOrderId, x.EventType }).IsUnique()
            .HasFilter("[EventType] <> 8");
        builder.HasOne<ShippingOrder>().WithMany().HasForeignKey(x => new { x.ShippingOrderId, x.BranchId })
            .HasPrincipalKey(x => new { x.Id, x.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<ShipmentReturn> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_ShipmentReturns_Inspection",
                "[InspectedAtUtc] IS NULL OR ([ReceivedAtUtc] IS NOT NULL AND [InspectedAtUtc] >= [ReceivedAtUtc])");
            table.HasCheckConstraint("CK_ShipmentReturns_Costs", """
                ([OutboundActual] IS NULL OR [OutboundActual] >= 0) AND ([ReturnActual] IS NULL OR [ReturnActual] >= 0)
                AND ([CostsConfirmedAtUtc] IS NULL OR ([OutboundActual] IS NOT NULL AND [ReturnActual] IS NOT NULL
                    AND [OutboundActual] + [ReturnActual] <= 9999999999999999.99))
                """);
            table.HasCheckConstraint("CK_ShipmentReturns_Decision", """
                (([LossBearer] IS NULL AND [DecidedById] IS NULL)
                 OR ([LossBearer] IS NOT NULL AND [LossBearer] IN (1, 2) AND [DecidedById] IS NOT NULL))
                AND (([ReceivedAtUtc] IS NULL AND [ReceivedById] IS NULL)
                  OR ([ReceivedAtUtc] IS NOT NULL AND [ReceivedById] IS NOT NULL))
                """);
            table.HasCheckConstraint("CK_ShipmentReturns_Correction", """
                LEN([Reason]) > 0 AND ([WebCorrectionKey] IS NULL OR LEN([WebCorrectionKey]) > 0)
                AND (([SaleReturnId] IS NULL AND [WebCorrectionKey] IS NULL)
                    OR (([SaleReturnId] IS NULL OR [WebCorrectionKey] IS NULL)
                    AND [ReceivedAtUtc] IS NOT NULL AND [CostsConfirmedAtUtc] IS NOT NULL AND [LossBearer] IS NOT NULL))
                """);
        });
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.HasIndex(x => x.ShippingOrderId).IsUnique();
        builder.HasIndex(x => x.SaleReturnId).IsUnique().HasFilter("[SaleReturnId] IS NOT NULL");
        builder.Property(x => x.WebCorrectionKey).HasMaxLength(100);
        builder.HasOne<ShippingOrder>().WithMany().HasForeignKey(x => new { x.ShippingOrderId, x.BranchId })
            .HasPrincipalKey(x => new { x.Id, x.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ShippingEvent>().WithMany().HasForeignKey(x => new { x.RefusalEventId, x.ShippingOrderId, x.BranchId })
            .HasPrincipalKey(x => new { x.Id, x.ShippingOrderId, x.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SaleReturn>().WithMany().HasForeignKey(x => new { x.SaleReturnId, x.BranchId })
            .HasPrincipalKey(x => new { x.Id, x.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.DecidedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ReceivedById).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<ShipmentReturnLine> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_ShipmentReturnLines_Source", """
            [SourceLineNo] > 0 AND [Quantity] > 0 AND [Disposition] IN (1, 2)
            AND (([SaleInvoiceLineId] IS NOT NULL AND [PriceLineId] IS NULL)
                OR ([SaleInvoiceLineId] IS NULL AND [PriceLineId] IS NOT NULL AND [SaleReturnLineId] IS NULL))
            """));
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.PrimitiveCollection(x => x.ProductUnitIds).HasDefaultValueSql("N'[]'");
        builder.HasIndex(x => new { x.ReturnId, x.SourceLineNo, x.Disposition }).IsUnique();
        builder.HasIndex(x => x.SaleReturnLineId).IsUnique().HasFilter("[SaleReturnLineId] IS NOT NULL");
        builder.HasOne<ShipmentReturn>().WithMany().HasForeignKey(x => new { x.ReturnId, x.BranchId })
            .HasPrincipalKey(x => new { x.Id, x.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SaleInvoiceLine>().WithMany().HasForeignKey(x => x.SaleInvoiceLineId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PriceLine>().WithMany().HasForeignKey(x => x.PriceLineId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SaleReturnLine>().WithMany().HasForeignKey(x => new { x.SaleReturnLineId, x.SaleInvoiceLineId })
            .HasPrincipalKey(x => new { x.Id, x.OriginalSaleLineId }).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<ShippingCustomerEffect> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_ShippingCustomerEffects_Kind",
            "([Kind] = 1 AND [SignedAmount] < 0) OR ([Kind] IN (2, 3) AND [SignedAmount] > 0)"));
        builder.HasIndex(x => new { x.ShippingOrderId, x.Kind }).IsUnique();
        builder.HasOne<ShippingOrder>().WithMany().HasForeignKey(x => new { x.ShippingOrderId, x.BranchId, x.CustomerId })
            .HasPrincipalKey(x => new { x.Id, x.BranchId, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ShippingEvent>().WithMany().HasForeignKey(x => new { x.EventId, x.ShippingOrderId, x.BranchId })
            .HasPrincipalKey(x => new { x.Id, x.ShippingOrderId, x.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
    }
}
