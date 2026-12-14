using Elmahata.Domain.Branches;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Purchasing;
using Elmahata.Domain.Shifts;
using Elmahata.Domain.Terminals;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class FinanceConfigurations :
    IEntityTypeConfiguration<FinanceActivation>,
    IEntityTypeConfiguration<MoneyAccount>,
    IEntityTypeConfiguration<MoneyTransaction>,
    IEntityTypeConfiguration<MoneyEntry>,
    IEntityTypeConfiguration<ExpenseCategory>,
    IEntityTypeConfiguration<Expense>,
    IEntityTypeConfiguration<Employee>,
    IEntityTypeConfiguration<SalaryTerm>,
    IEntityTypeConfiguration<EmployeeAdvance>,
    IEntityTypeConfiguration<PayrollRun>,
    IEntityTypeConfiguration<AdvanceDeduction>,
    IEntityTypeConfiguration<PayrollPayment>
{
    public void Configure(EntityTypeBuilder<FinanceActivation> builder)
    {
        builder.HasKey(x => x.BranchId);
        builder.Property(x => x.BranchId).ValueGeneratedNever();
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_FinanceActivations_Reason", "LEN([Reason]) > 0");
        });
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ActivatedById).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<MoneyAccount> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_MoneyAccounts_Shape", """
                ([Kind] = 1 AND [TerminalId] IS NOT NULL AND [PaymentMethodId] IS NULL AND [WalletKey] IS NULL)
                OR ([Kind] = 2 AND [TerminalId] IS NULL AND [PaymentMethodId] IS NOT NULL AND [WalletKey] IS NOT NULL AND LEN([WalletKey]) > 0)
                """);
            table.HasCheckConstraint("CK_MoneyAccounts_Balance", "[Balance] >= 0 AND ([IsActive] = 1 OR [Balance] = 0)");
            table.HasCheckConstraint("CK_MoneyAccounts_Name", "LEN([Name]) > 0");
        });
        builder.Property(x => x.Name).HasMaxLength(160);
        builder.Property(x => x.WalletKey).HasMaxLength(100);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => x.TerminalId).IsUnique().HasFilter("[TerminalId] IS NOT NULL");
        builder.HasIndex(x => new { x.BranchId, x.WalletKey }).IsUnique().HasFilter("[WalletKey] IS NOT NULL");
        builder.HasIndex(x => new { x.BranchId, x.PaymentMethodId });
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Terminal>().WithMany().HasForeignKey(x => x.TerminalId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PaymentMethod>().WithMany().HasForeignKey(x => x.PaymentMethodId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<MoneyTransaction> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_MoneyTransactions_Kind", "[Kind] BETWEEN 1 AND 13");
            table.HasCheckConstraint("CK_MoneyTransactions_Source", """
                ([Kind] = 5 AND [CustomerPaymentId] IS NOT NULL AND [SupplierPaymentId] IS NULL AND [SourceEvent] IS NULL)
                OR ([Kind] = 6 AND [CustomerPaymentId] IS NULL AND [SupplierPaymentId] IS NOT NULL AND [SourceEvent] IS NOT NULL AND [SourceEvent] IN (1, 2))
                OR ([Kind] NOT IN (5, 6) AND [CustomerPaymentId] IS NULL AND [SupplierPaymentId] IS NULL AND [SourceEvent] IS NULL)
                """);
            table.HasCheckConstraint("CK_MoneyTransactions_Reversal", "[ReversalOfId] IS NULL OR ([ReversalOfId] <> [Id] AND [Kind] IN (5, 6, 11, 13))");
            table.HasCheckConstraint("CK_MoneyTransactions_Number", "[Number] IS NULL OR LEN([Number]) > 0");
        });
        builder.Property(x => x.Number).HasMaxLength(40);
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.Property(x => x.Reference).HasMaxLength(200);
        builder.HasIndex(x => x.CustomerPaymentId).IsUnique().HasFilter("[CustomerPaymentId] IS NOT NULL");
        builder.HasIndex(x => new { x.SupplierPaymentId, x.SourceEvent }).IsUnique().HasFilter("[SupplierPaymentId] IS NOT NULL AND [SourceEvent] IS NOT NULL");
        builder.HasIndex(x => x.ReversalOfId).IsUnique().HasFilter("[ReversalOfId] IS NOT NULL");
        builder.HasIndex(x => new { x.BranchId, x.Number }).IsUnique().HasFilter("[Number] IS NOT NULL");
        builder.HasIndex(x => new { x.BranchId, x.OccurredAtUtc, x.Id });
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerPayment>().WithMany().HasForeignKey(x => x.CustomerPaymentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SupplierPayment>().WithMany().HasForeignKey(x => x.SupplierPaymentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MoneyTransaction>().WithMany().HasForeignKey(x => new { x.BranchId, x.ReversalOfId })
            .HasPrincipalKey(x => new { x.BranchId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<MoneyEntry> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_MoneyEntries_Amount", "[SignedAmount] <> 0 AND [BalanceAfter] >= 0 AND [LineNo] > 0");
            table.HasCheckConstraint("CK_MoneyEntries_Role", """
                ([Role] IN (1, 4, 7) AND [SignedAmount] > 0)
                OR ([Role] IN (2, 3, 5) AND [SignedAmount] < 0) OR [Role] = 6
                """);
        });
        builder.HasIndex(x => new { x.TransactionId, x.LineNo }).IsUnique();
        builder.HasIndex(x => new { x.AccountId, x.Id });
        builder.HasIndex(x => new { x.ShiftId, x.Id });
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MoneyTransaction>().WithMany().HasForeignKey(x => new { x.BranchId, x.TransactionId })
            .HasPrincipalKey(x => new { x.BranchId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MoneyAccount>().WithMany().HasForeignKey(x => new { x.BranchId, x.AccountId })
            .HasPrincipalKey(x => new { x.BranchId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Shift>().WithMany().HasForeignKey(x => x.ShiftId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<ExpenseCategory> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_ExpenseCategories_Name", "LEN([Name]) > 0 AND LEN([NormalizedName]) > 0");
            table.HasCheckConstraint("CK_ExpenseCategories_SystemKind", "[SystemKind] IS NULL OR ([SystemKind] IN (2, 3) AND [IsActive] = 1)");
        });
        builder.Property(x => x.Name).HasMaxLength(160);
        builder.Property(x => x.NormalizedName).HasMaxLength(160);
        builder.HasIndex(x => new { x.BranchId, x.NormalizedName }).IsUnique();
        builder.HasIndex(x => new { x.BranchId, x.SystemKind }).IsUnique().HasFilter("[SystemKind] IS NOT NULL");
        builder.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<Expense> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_Expenses_Source", """
                ([ExpenseKind] IN (1, 2) AND [MoneyTransactionId] IS NOT NULL AND [PayrollRunId] IS NULL)
                OR ([ExpenseKind] = 3 AND [MoneyTransactionId] IS NULL AND [PayrollRunId] IS NOT NULL AND [ReversalOfExpenseId] IS NULL)
                """);
            table.HasCheckConstraint("CK_Expenses_Amount", """
                ([ReversalOfExpenseId] IS NULL AND [SignedAmount] > 0)
                OR ([ReversalOfExpenseId] IS NOT NULL AND [ReversalOfExpenseId] <> [Id] AND [SignedAmount] < 0)
                """);
        });
        builder.Property(x => x.CategoryNameSnapshot).HasMaxLength(160);
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.HasIndex(x => x.PayrollRunId).IsUnique().HasFilter("[PayrollRunId] IS NOT NULL");
        builder.HasIndex(x => new { x.MoneyTransactionId, x.ExpenseKind }).IsUnique().HasFilter("[MoneyTransactionId] IS NOT NULL");
        builder.HasIndex(x => x.ReversalOfExpenseId).IsUnique().HasFilter("[ReversalOfExpenseId] IS NOT NULL");
        builder.HasIndex(x => new { x.BranchId, x.RecognizedAtUtc, x.CategoryId });
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ExpenseCategory>().WithMany().HasForeignKey(x => new { x.BranchId, x.CategoryId })
            .HasPrincipalKey(x => new { x.BranchId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MoneyTransaction>().WithMany().HasForeignKey(x => new { x.BranchId, x.MoneyTransactionId })
            .HasPrincipalKey(x => new { x.BranchId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PayrollRun>().WithMany().HasForeignKey(x => new { x.BranchId, x.PayrollRunId })
            .HasPrincipalKey(x => new { x.BranchId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Expense>().WithMany().HasForeignKey(x => new { x.BranchId, x.ReversalOfExpenseId })
            .HasPrincipalKey(x => new { x.BranchId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<Employee> builder)
    {
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => x.UserId).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<SalaryTerm> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_SalaryTerms_Terms", "DAY([EffectiveMonth]) = 1 AND [MonthlySalary] > 0 AND [PayDay] BETWEEN 1 AND 31");
        });
        builder.HasIndex(x => new { x.EmployeeId, x.EffectiveMonth }).IsUnique();
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<EmployeeAdvance> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_EmployeeAdvances_Amount", "[Amount] > 0 AND LEN([Reason]) > 0");
        });
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.HasIndex(x => x.MoneyTransactionId).IsUnique();
        builder.HasIndex(x => new { x.EmployeeId, x.PaidAtUtc, x.Id });
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MoneyTransaction>().WithMany().HasForeignKey(x => new { x.BranchId, x.MoneyTransactionId })
            .HasPrincipalKey(x => new { x.BranchId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ApprovedById).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<PayrollRun> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_PayrollRuns_Month", "DAY([SalaryMonth]) = 1 AND [DueDate] BETWEEN [SalaryMonth] AND EOMONTH([SalaryMonth])");
            table.HasCheckConstraint("CK_PayrollRuns_Amounts", """
                [GrossSalary] > 0 AND [AdvanceDeducted] BETWEEN 0 AND [GrossSalary]
                AND [NetPayable] = [GrossSalary] - [AdvanceDeducted]
                """);
            table.HasCheckConstraint("CK_PayrollRuns_Number", "LEN([Number]) > 0");
        });
        builder.Property(x => x.EmployeeNameSnapshot).HasMaxLength(200);
        builder.Property(x => x.Number).HasMaxLength(40);
        builder.HasIndex(x => new { x.EmployeeId, x.SalaryMonth }).IsUnique();
        builder.HasIndex(x => new { x.BranchId, x.Number }).IsUnique();
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SalaryTerm>().WithMany().HasForeignKey(x => new { x.BranchId, x.EmployeeId, x.SalaryTermId })
            .HasPrincipalKey(x => new { x.BranchId, x.EmployeeId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ApprovedById).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<AdvanceDeduction> builder)
    {
        builder.HasKey(x => new { x.PayrollRunId, x.AdvanceId });
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_AdvanceDeductions_Amount", "[Amount] > 0");
        });
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PayrollRun>().WithMany().HasForeignKey(x => new { x.BranchId, x.EmployeeId, x.PayrollRunId })
            .HasPrincipalKey(x => new { x.BranchId, x.EmployeeId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EmployeeAdvance>().WithMany().HasForeignKey(x => new { x.EmployeeId, x.AdvanceId })
            .HasPrincipalKey(x => new { x.EmployeeId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<PayrollPayment> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_PayrollPayments_Amount", "[Amount] > 0");
        });
        builder.HasIndex(x => x.MoneyTransactionId).IsUnique();
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PayrollRun>().WithMany().HasForeignKey(x => new { x.BranchId, x.PayrollRunId })
            .HasPrincipalKey(x => new { x.BranchId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MoneyTransaction>().WithMany().HasForeignKey(x => new { x.BranchId, x.MoneyTransactionId })
            .HasPrincipalKey(x => new { x.BranchId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.PaidById).OnDelete(DeleteBehavior.Restrict);
    }
}
