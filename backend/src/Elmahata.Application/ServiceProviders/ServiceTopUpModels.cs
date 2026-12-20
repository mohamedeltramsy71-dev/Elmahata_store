using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;

namespace Elmahata.Application.ServiceProviders;

public class ServiceTopUpOperationRequest : ServiceDirectoryVersion
{
    public Guid OperationId { get; init; }

    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Reference { get; init; }
}

public sealed class RecordServiceTopUpRequest : ServiceTopUpOperationRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    public decimal? Amount { get; init; }

    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Reason { get; init; }
}

public sealed class ReverseServiceTopUpRequest : ServiceTopUpOperationRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;
}

public sealed class ServiceTopUpQuery : ServiceDirectoryQuery
{
    public DateOnly? Date { get; init; }
}

public sealed record ServiceTopUpDetails(long Id, long MachineId, Guid OperationId, DateOnly BusinessDate,
    decimal SignedAmount, long? ReversalOfId, int ActorId, DateTime RecordedAtUtc, string? Reference, string? Reason);

public sealed record ServiceTopUpResult(ServiceTopUpDetails Entry, decimal NetTopUps, byte[] RowVersion);

public sealed record ServiceTopUpHistory(DateOnly BusinessDate, decimal NetTopUps, byte[] RowVersion,
    PagedResult<ServiceTopUpDetails> Entries);
