using Elmahata.Domain.Customers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class CustomerLedgerConfigurations :
    IEntityTypeConfiguration<Customer>,
    IEntityTypeConfiguration<CustomerBranchBalance>,
    IEntityTypeConfiguration<CustomerEntry>,
    IEntityTypeConfiguration<CustomerPayment>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_Customers_Identity", "[Id] > 0 AND LEN([FullName]) > 0 AND LEN([NormalizedPhone]) > 0");
        });

        builder.Property(customer => customer.FullName).HasMaxLength(200);
        builder.Property(customer => customer.SearchName).HasMaxLength(200);
        builder.Property(customer => customer.Phone).HasMaxLength(30);
        builder.Property(customer => customer.NormalizedPhone).HasMaxLength(20);

        builder.HasIndex(customer => customer.NormalizedPhone).IsUnique();
        builder.HasIndex(customer => customer.SearchName);
    }

    public void Configure(EntityTypeBuilder<CustomerBranchBalance> builder)
    {
        builder.HasKey(balance => new { balance.CustomerId, balance.BranchId });
        builder.Property(balance => balance.RowVersion).IsRowVersion();

        builder.HasOne(balance => balance.Customer).WithMany()
            .HasForeignKey(balance => balance.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(balance => balance.Branch).WithMany()
            .HasForeignKey(balance => balance.BranchId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<CustomerEntry> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_CustomerEntries_Source", """
                ([ShippingEffectId] IS NULL AND (
                    ([Kind] = 1 AND [SignedAmount] > 0 AND [SaleInvoiceId] IS NOT NULL
                        AND [SaleReturnId] IS NULL AND [PaymentId] IS NULL AND [CancellationId] IS NULL AND [ReversalOfEntryId] IS NULL)
                    OR ([Kind] = 3 AND [SignedAmount] < 0 AND [SaleReturnId] IS NOT NULL
                        AND [SaleInvoiceId] IS NULL AND [PaymentId] IS NULL AND [CancellationId] IS NULL AND [ReversalOfEntryId] IS NULL)
                    OR (([Kind] = 2 AND [SignedAmount] < 0 OR [Kind] = 4 AND [SignedAmount] > 0)
                        AND [PaymentId] IS NOT NULL AND [SaleInvoiceId] IS NULL AND [SaleReturnId] IS NULL
                        AND [CancellationId] IS NULL AND [ReversalOfEntryId] IS NULL)
                    OR ([Kind] = 5 AND [SignedAmount] <> 0 AND [ReversalOfEntryId] IS NOT NULL
                        AND [ReversalOfEntryId] <> [Id] AND [SaleInvoiceId] IS NULL AND [SaleReturnId] IS NULL
                        AND (([PaymentId] IS NULL AND [CancellationId] IS NOT NULL)
                          OR ([PaymentId] IS NOT NULL AND [CancellationId] IS NULL)))
                ))
                OR ([ShippingEffectId] IS NOT NULL AND [SaleInvoiceId] IS NULL AND [SaleReturnId] IS NULL
                    AND [PaymentId] IS NULL AND [CancellationId] IS NULL AND [ReversalOfEntryId] IS NULL
                    AND (([Kind] = 6 AND [SignedAmount] < 0) OR ([Kind] IN (7, 8) AND [SignedAmount] > 0)))
                """);
        });

        builder.HasIndex(entry => new { entry.BranchId, entry.CustomerId, entry.OccurredAtUtc, entry.Id });
        builder.HasIndex(entry => entry.SaleInvoiceId).IsUnique().HasFilter("[SaleInvoiceId] IS NOT NULL");
        builder.HasIndex(entry => entry.SaleReturnId).IsUnique().HasFilter("[SaleReturnId] IS NOT NULL");
        builder.HasIndex(entry => entry.PaymentId).IsUnique().HasFilter("[PaymentId] IS NOT NULL");
        builder.HasIndex(entry => entry.CancellationId).IsUnique().HasFilter("[CancellationId] IS NOT NULL");
        builder.HasIndex(entry => entry.ShippingEffectId).IsUnique().HasFilter("[ShippingEffectId] IS NOT NULL");
        builder.HasIndex(entry => entry.ReversalOfEntryId).IsUnique().HasFilter("[ReversalOfEntryId] IS NOT NULL");

        builder.HasOne(entry => entry.BranchBalance).WithMany()
            .HasForeignKey(entry => new { entry.CustomerId, entry.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(entry => entry.CreatedBy).WithMany()
            .HasForeignKey(entry => entry.CreatedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(entry => entry.SaleInvoice).WithMany()
            .HasForeignKey(entry => new { entry.SaleInvoiceId, entry.BranchId })
            .HasPrincipalKey(source => new { source.Id, source.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(entry => entry.SaleReturn).WithMany()
            .HasForeignKey(entry => new { entry.SaleReturnId, entry.BranchId })
            .HasPrincipalKey(source => new { source.Id, source.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(entry => entry.Payment).WithMany()
            .HasForeignKey(entry => new { entry.PaymentId, entry.BranchId })
            .HasPrincipalKey(source => new { source.Id, source.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(entry => entry.Cancellation).WithMany()
            .HasForeignKey(entry => new { entry.CancellationId, entry.BranchId })
            .HasPrincipalKey(source => new { source.Id, source.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(entry => entry.ShippingEffect).WithMany()
            .HasForeignKey(entry => new { entry.ShippingEffectId, entry.CustomerId, entry.BranchId })
            .HasPrincipalKey(effect => new { effect.Id, effect.CustomerId, effect.BranchId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(entry => entry.ReversalOfEntry).WithMany()
            .HasForeignKey(entry => new { entry.ReversalOfEntryId, entry.CustomerId, entry.BranchId })
            .HasPrincipalKey(entry => new { entry.Id, entry.CustomerId, entry.BranchId }).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<CustomerPayment> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_CustomerPayments_MethodSnapshot",
                "[PaymentMethodKindSnapshot] BETWEEN 1 AND 3 AND LEN([PaymentMethodNameSnapshot]) > 0");
            table.HasCheckConstraint("CK_CustomerPayments_Amounts", "[Direction] IN (1, 2) AND [Amount] > 0");
            table.HasCheckConstraint("CK_CustomerPayments_Source", """
                ([Purpose] = 6 AND [ReversalOfPaymentId] IS NOT NULL AND [ReversalOfPaymentId] <> [Id]
                    AND [Reason] IS NOT NULL AND [InvoiceId] IS NULL AND [ReturnId] IS NULL AND [ExchangeId] IS NULL)
                OR ([ReversalOfPaymentId] IS NULL AND [CancellationId] IS NULL AND
                    (([Purpose] = 1 AND [Direction] = 1 AND [InvoiceId] IS NOT NULL AND [ReturnId] IS NULL AND [ExchangeId] IS NULL)
                    OR ([Purpose] = 2 AND [Direction] = 1 AND [CustomerId] IS NOT NULL
                        AND [InvoiceId] IS NULL AND [ReturnId] IS NULL AND [ExchangeId] IS NULL)
                    OR ([Purpose] = 3 AND [Direction] = 2 AND [ReturnId] IS NOT NULL AND [InvoiceId] IS NULL AND [ExchangeId] IS NULL)
                    OR ([Purpose] = 4 AND [ExchangeId] IS NOT NULL AND
                        (([Direction] = 1 AND [InvoiceId] IS NOT NULL AND [ReturnId] IS NULL)
                         OR ([Direction] = 2 AND [ReturnId] IS NOT NULL AND [InvoiceId] IS NULL)))
                    OR ([Purpose] = 5 AND [Direction] = 2 AND [CustomerId] IS NOT NULL AND [Reason] IS NOT NULL
                        AND [InvoiceId] IS NULL AND [ReturnId] IS NULL AND [ExchangeId] IS NULL)))
                """);
        });

        builder.Property(payment => payment.Number).HasMaxLength(20);
        builder.Property(payment => payment.WalletReference).HasMaxLength(100);
        builder.Property(payment => payment.PaymentMethodNameSnapshot).HasMaxLength(60);
        builder.Property(payment => payment.Reason).HasMaxLength(300);

        builder.HasIndex(payment => new { payment.BranchId, payment.Number }).IsUnique();
        builder.HasIndex(payment => new { payment.BranchId, payment.PostedAtUtc, payment.Id });
        builder.HasIndex(payment => new { payment.ShiftId, payment.PostedAtUtc });
        builder.HasIndex(payment => payment.ReversalOfPaymentId).IsUnique().HasFilter("[ReversalOfPaymentId] IS NOT NULL");

        builder.HasOne(payment => payment.Branch).WithMany()
            .HasForeignKey(payment => payment.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(payment => payment.PostedBy).WithMany()
            .HasForeignKey(payment => payment.PostedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(payment => payment.Shift).WithMany()
            .HasForeignKey(payment => new { payment.ShiftId, payment.BranchId })
            .HasPrincipalKey(shift => new { shift.Id, shift.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(payment => payment.Customer).WithMany()
            .HasForeignKey(payment => payment.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(payment => payment.PaymentMethod).WithMany()
            .HasForeignKey(payment => payment.PaymentMethodId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(payment => payment.Invoice).WithMany()
            .HasForeignKey(payment => new { payment.InvoiceId, payment.BranchId })
            .HasPrincipalKey(source => new { source.Id, source.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(payment => payment.Return).WithMany()
            .HasForeignKey(payment => new { payment.ReturnId, payment.BranchId })
            .HasPrincipalKey(source => new { source.Id, source.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(payment => payment.Exchange).WithMany()
            .HasForeignKey(payment => new { payment.ExchangeId, payment.BranchId })
            .HasPrincipalKey(source => new { source.Id, source.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(payment => payment.Cancellation).WithMany()
            .HasForeignKey(payment => new { payment.CancellationId, payment.BranchId })
            .HasPrincipalKey(source => new { source.Id, source.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(payment => payment.ReversalOfPayment).WithMany()
            .HasForeignKey(payment => new { payment.ReversalOfPaymentId, payment.BranchId })
            .HasPrincipalKey(source => new { source.Id, source.BranchId }).OnDelete(DeleteBehavior.Restrict);
    }
}
