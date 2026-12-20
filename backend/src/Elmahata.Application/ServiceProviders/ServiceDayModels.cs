using Elmahata.Domain.ServiceProviders;

namespace Elmahata.Application.ServiceProviders;

public sealed class CloseServiceDayRequest : ServiceDirectoryVersion
{
    public Guid OperationId { get; init; }
    public decimal? ClosingBalance { get; init; }
    public bool NoMovement { get; init; }
}

public sealed record ServiceDayDetails(DateOnly BusinessDate, long MachineId, long ProviderId, byte[] MachineVersion,
    ServiceDayStatus Status, decimal? OpeningBalance, decimal NetTopUps, decimal? AvailableBeforeUsage,
    decimal? ClosingBalance, decimal? ConsumedAmount, int? Revision, DateOnly? FirstMissingDate);
