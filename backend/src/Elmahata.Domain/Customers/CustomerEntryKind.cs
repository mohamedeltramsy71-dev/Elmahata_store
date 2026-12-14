namespace Elmahata.Domain.Customers;

public enum CustomerEntryKind
{
    Sale = 1,
    Receipt = 2,
    Return = 3,
    Refund = 4,
    Reversal = 5,
    CodAssigned = 6,
    CodReleased = 7,
    RefusalCharge = 8,
}
