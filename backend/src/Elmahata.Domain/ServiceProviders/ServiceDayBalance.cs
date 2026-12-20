using Elmahata.Domain.Sales;

namespace Elmahata.Domain.ServiceProviders;

public enum ServiceDayStatus
{
    AwaitingPriorClose,
    Open,
    Closed,
}

/// <summary>A machine's available balance before usage on one business date.</summary>
public sealed class ServiceDayBalance
{
    public ServiceDayBalance(DateOnly businessDate, decimal? openingBalance, decimal netTopUps)
    {
        BusinessDate = businessDate;
        OpeningBalance = openingBalance is { } opening ? SalesMoney.Amount(opening, nameof(openingBalance)) : null;
        NetTopUps = SalesMoney.Amount(netTopUps, nameof(netTopUps));
    }

    public DateOnly BusinessDate { get; }
    public decimal? OpeningBalance { get; }
    public decimal NetTopUps { get; }
    public decimal? AvailableBeforeUsage => OpeningBalance + NetTopUps;
    public ServiceDayStatus Status => OpeningBalance.HasValue ? ServiceDayStatus.Open : ServiceDayStatus.AwaitingPriorClose;

    public ServiceDayClosure Close(decimal closingBalance, DateOnly firstMissingDate)
    {
        if (firstMissingDate != BusinessDate || OpeningBalance is not { } opening)
        {
            throw new InvalidOperationException("Close the earliest missing business day first.");
        }

        return new ServiceDayClosure(BusinessDate, opening, NetTopUps, closingBalance);
    }
}

/// <summary>The balance and measured usage recorded by a closure.</summary>
public sealed class ServiceDayClosure
{
    internal ServiceDayClosure(DateOnly businessDate, decimal openingBalance, decimal netTopUps, decimal closingBalance)
    {
        BusinessDate = businessDate;
        OpeningBalance = openingBalance;
        NetTopUps = netTopUps;
        ClosingBalance = SalesMoney.Amount(closingBalance, nameof(closingBalance));
        var consumed = OpeningBalance + NetTopUps - ClosingBalance;
        if (consumed < 0m)
        {
            throw new InvalidOperationException("The closing reading exceeds the available balance.");
        }

        ConsumedAmount = SalesMoney.Amount(consumed, nameof(ConsumedAmount));
    }

    public DateOnly BusinessDate { get; }
    public ServiceDayStatus Status => ServiceDayStatus.Closed;
    public decimal OpeningBalance { get; }
    public decimal NetTopUps { get; }
    public decimal ClosingBalance { get; }
    public decimal ConsumedAmount { get; }
}
