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

public sealed class CorrectServiceDayRequest : ServiceDirectoryVersion
{
    public Guid OperationId { get; init; }
    public long? OriginalTopUpId { get; init; }
    public decimal? NewTopUpAmount { get; init; }
    public decimal? ClosingBalance { get; init; }

    [System.ComponentModel.DataAnnotations.Required(ErrorMessage = Elmahata.Application.Common.ValidationMessages.Required)]
    [System.ComponentModel.DataAnnotations.MaxLength(300, ErrorMessage = Elmahata.Application.Common.ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;

    [System.ComponentModel.DataAnnotations.MaxLength(100, ErrorMessage = Elmahata.Application.Common.ValidationMessages.MaxLength)]
    public string? Reference { get; init; }
}

public sealed record ServiceCorrectedClosure(long Id, DateOnly BusinessDate, int Revision, long? SupersedesId,
    decimal OpeningBalance, decimal NetTopUps, decimal ClosingBalance, decimal ConsumedAmount);

public sealed record ServiceCorrectionResult(Guid OperationId, long OperationRowId, long MachineId, DateOnly BusinessDate,
    decimal NetTopUps, byte[] MachineVersion, IReadOnlyList<ServiceTopUpDetails> TopUps, IReadOnlyList<ServiceCorrectedClosure> Closures);
