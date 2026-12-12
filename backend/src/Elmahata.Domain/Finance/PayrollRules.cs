using Elmahata.Domain.Common;

namespace Elmahata.Domain.Finance;

public sealed record OutstandingAdvance(long Id, int EmployeeId, DateTime PaidAtUtc, decimal Outstanding);
public sealed record AdvanceAllocation(long AdvanceId, decimal Deducted, decimal Remaining);

public sealed class SalaryPreview
{
    internal SalaryPreview(decimal gross, List<AdvanceAllocation> allocations)
    {
        Gross = gross;
        Allocations = allocations.AsReadOnly();
    }

    public decimal Gross { get; }
    public IReadOnlyList<AdvanceAllocation> Allocations { get; }
    public decimal Deducted => Allocations.Sum(a => a.Deducted);
    public decimal NetPayable => Gross - Deducted;
    public decimal EligibleDebtRemaining => Allocations.Sum(a => a.Remaining);

    public decimal RemainingPay(decimal paid)
    {
        FinanceRules.Amount(paid, true);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(paid, NetPayable);
        return NetPayable - paid;
    }

    public decimal AfterPayment(decimal paid, decimal amount)
    {
        var remaining = RemainingPay(paid);
        FinanceRules.Amount(amount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(amount, remaining);
        return remaining - amount;
    }
}

public static class PayrollRules
{
    public static DateOnly DueDate(DateOnly salaryMonth, int payDay)
    {
        if (salaryMonth.Day != 1)
        {
            throw new ArgumentException("Use the first day of the salary month.", nameof(salaryMonth));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(payDay, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(payDay, 31);
        return salaryMonth.AddDays(Math.Min(payDay, DateTime.DaysInMonth(salaryMonth.Year, salaryMonth.Month)) - 1);
    }

    /// <summary>Supply the exclusive UTC end of the Cairo due day from the business calendar.</summary>
    public static SalaryPreview Allocate(int employeeId, decimal gross, DateTime endExclusiveUtc,
        IEnumerable<OutstandingAdvance> advances)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(employeeId);
        FinanceRules.Amount(gross);
        if (endExclusiveUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("UTC required.", nameof(endExclusiveUtc));
        }

        var seen = new HashSet<long>();
        var allocations = new List<AdvanceAllocation>();
        decimal available = gross;
        foreach (var advance in advances.OrderBy(a => a.PaidAtUtc).ThenBy(a => a.Id))
        {
            if (advance.EmployeeId != employeeId || advance.Id <= 0 || !seen.Add(advance.Id)
                || advance.PaidAtUtc.Kind != DateTimeKind.Utc)
            {
                throw new ArgumentException("Invalid advance identity or timestamp.", nameof(advances));
            }

            FinanceRules.Amount(advance.Outstanding, true);
            if (advance.PaidAtUtc >= endExclusiveUtc || advance.Outstanding == 0)
            {
                continue;
            }

            var deducted = Math.Min(available, advance.Outstanding);
            allocations.Add(new(advance.Id, deducted, advance.Outstanding - deducted));
            available -= deducted;
        }

        return new SalaryPreview(gross, allocations);
    }
}

public sealed record ProfitSummary(decimal NetSales, decimal KnownCost, decimal Expenses,
    decimal? GrossProfit, decimal? NetProfit, decimal? MarginPercent);

public static class ProfitRules
{
    public static ProfitSummary Calculate(decimal netSales, decimal knownCost, decimal signedExpenses, bool hasUnknownCost)
    {
        if (hasUnknownCost)
        {
            return new(netSales, knownCost, signedExpenses, null, null, null);
        }

        decimal gross = Money.Round2(netSales - knownCost);
        decimal net = Money.Round2(gross - signedExpenses);
        return new(netSales, knownCost, signedExpenses, gross, net,
            netSales > 0 ? Money.Round2(100m * net / netSales) : null);
    }
}
