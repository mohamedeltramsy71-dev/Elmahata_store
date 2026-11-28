using Elmahata.Domain.Common;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Terminals;

namespace Elmahata.Domain.Shifts;

/// <summary>
/// A cashier's work period on one terminal, with the cash drawer count.
/// A closed shift is never changed: corrections are made with new records.
/// </summary>
public class Shift : AuditableEntity, IBranchOwned
{
    private Shift()
    {
    }

    public long Id { get; private set; }

    public int BranchId { get; set; }

    public int TerminalId { get; private set; }

    public Terminal Terminal { get; private set; } = null!;

    public int CashierId { get; private set; }

    public User Cashier { get; private set; } = null!;

    public DateTime OpenedAtUtc { get; private set; }

    public decimal OpeningCash { get; private set; }

    public DateTime? ClosedAtUtc { get; private set; }

    public int? ClosedById { get; private set; }

    public User? ClosedBy { get; private set; }

    /// <summary>Calculated when the shift is closed and kept as a snapshot.</summary>
    public decimal? ExpectedCash { get; private set; }

    /// <summary>What the cashier actually counted.</summary>
    public decimal? ActualCash { get; private set; }

    /// <summary>Actual minus expected. A negative value is a shortage.</summary>
    public decimal? Difference { get; private set; }

    public ShiftStatus Status { get; private set; }

    public string? Notes { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static Shift Open(
        int branchId,
        int terminalId,
        int cashierId,
        DateTime openedAtUtc,
        decimal openingCash)
    {
        EnsureCountedCash(openingCash, nameof(openingCash));

        return new Shift
        {
            BranchId = branchId,
            TerminalId = terminalId,
            CashierId = cashierId,
            OpenedAtUtc = openedAtUtc,
            OpeningCash = openingCash,
            Status = ShiftStatus.Open,
        };
    }

    public void Close(
        int closedById,
        DateTime closedAtUtc,
        decimal expectedCash,
        decimal actualCash,
        string? notes = null)
    {
        if (Status == ShiftStatus.Closed)
        {
            throw new InvalidOperationException("The shift is already closed.");
        }

        EnsureCountedCash(actualCash, nameof(actualCash));

        ClosedById = closedById;
        ClosedAtUtc = closedAtUtc;
        ExpectedCash = Money.Round2(expectedCash);
        ActualCash = actualCash;
        Difference = actualCash - ExpectedCash;
        Notes = notes;
        Status = ShiftStatus.Closed;
    }

    // Counted money cannot be negative or have fractions smaller than a piaster.
    private static void EnsureCountedCash(decimal amount, string parameterName)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount, parameterName);

        if (Money.Round2(amount) != amount)
        {
            throw new ArgumentException("Cash cannot have more than two decimal places.", parameterName);
        }
    }
}
