using Elmahata.Domain.Common;
using Elmahata.Domain.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Shouldly;

namespace Elmahata.UnitTests.Persistence;

public class FinanceModelTests
{
    [Fact]
    public void The_finance_tables_are_filtered_and_only_master_data_is_mutable()
    {
        using var db = TestDbContext.Create();
        var tables = db.Model.GetEntityTypes()
            .Where(e => e.ClrType.Namespace == typeof(MoneyEntry).Namespace).ToList();
        tables.Count.ShouldBe(12);
        tables.ShouldAllBe(e => e.GetQueryFilter() != null);
        tables.Where(e => !typeof(IAppendOnly).IsAssignableFrom(e.ClrType))
            .Select(e => e.ClrType.Name).Order().ToArray()
            .ShouldBe(new[] { "Employee", "ExpenseCategory", "MoneyAccount" });
    }

    [Fact]
    public void A_deduction_cannot_mix_employees_even_across_branches()
    {
        using var db = TestDbContext.Create();
        var keys = db.Model.FindEntityType(typeof(AdvanceDeduction))!.GetForeignKeys();
        keys.Single(k => k.PrincipalEntityType.ClrType == typeof(EmployeeAdvance))
            .Properties.Select(p => p.Name).ToArray().ShouldBe(new[] { "EmployeeId", "AdvanceId" });
        keys.Single(k => k.PrincipalEntityType.ClrType == typeof(PayrollRun))
            .Properties.Select(p => p.Name).ToArray().ShouldBe(new[] { "BranchId", "EmployeeId", "PayrollRunId" });
    }

    [Fact]
    public void Changing_posted_entries_is_rejected_before_sql()
    {
        using var db = TestDbContext.Create();
        var entry = new MoneyEntry { Id = 1, BranchId = 1, SignedAmount = 5 };
        db.Attach(entry);
        entry.SignedAmount = 15;
        Should.Throw<InvalidOperationException>(() => db.SaveChanges()).Message.ShouldContain("append only");
    }

    [Fact]
    public void Schema_upgrade_preserves_legacy_tables_and_does_not_activate_branches()
    {
        using var db = TestDbContext.Create();
        var sql = db.GetService<IMigrator>().GenerateScript("20261212021127_EnableDamagedSaleReturns", "AddFinancePayrollSchema");
        sql.ShouldContain("CREATE TABLE [MoneyEntries]");
        sql.ShouldContain("CREATE TABLE [FinanceActivations]");
        sql.ShouldContain("FK_MoneyAccounts_Terminals_FinanceBranch");
        sql.ShouldContain("FK_MoneyTransactions_SupplierPayments_FinanceBranch");
        sql.ShouldContain("FK_MoneyTransactions_CustomerPayments_FinanceBranch");
        sql.ShouldContain("FK_MoneyEntries_Shifts_FinanceBranch");
        sql.ShouldNotContain("DROP INDEX");
        sql.ShouldNotContain("DROP TABLE");
        sql.ShouldNotContain("DROP COLUMN");
        sql.ShouldNotContain("INSERT INTO [FinanceActivations]");
        sql.ShouldNotContain("INSERT INTO [MoneyEntries]");
    }
}
