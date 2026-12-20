using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;

namespace Elmahata.Application.ServiceProviders;

public class ServiceDirectoryQuery
{
    public bool IncludeInactive { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, 100, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = 20;
}

public sealed class ServiceCompanyQuery : ServiceDirectoryQuery
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }
}

public sealed class CreateServiceCompanyRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(160, ErrorMessage = ValidationMessages.MaxLength)]
    public string Name { get; init; } = string.Empty;
}

public class ServiceDirectoryVersion
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MinLength(8, ErrorMessage = "نسخة السجل غير صالحة.")]
    [MaxLength(8, ErrorMessage = "نسخة السجل غير صالحة.")]
    public byte[] RowVersion { get; init; } = [];
}

public sealed class RenameServiceDirectoryRequest : ServiceDirectoryVersion
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(160, ErrorMessage = ValidationMessages.MaxLength)]
    public string Name { get; init; } = string.Empty;
}

public sealed class RegisterServiceMachineRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(64, ErrorMessage = ValidationMessages.MaxLength)]
    public string Code { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(160, ErrorMessage = ValidationMessages.MaxLength)]
    public string DisplayName { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required)]
    public decimal? InitialBalance { get; init; }
}

public class StopServiceDirectoryRequest : ServiceDirectoryVersion
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;
}

public sealed class RetireServiceMachineRequest : StopServiceDirectoryRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    public DateOnly? RetiredOn { get; init; }
}

public sealed class CorrectServiceOpeningRequest : StopServiceDirectoryRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    public decimal? InitialBalance { get; init; }
}

public sealed record ServiceCompanyDetails(long Id, int BranchId, string Name, DateTime? DisabledAtUtc, byte[] RowVersion);

public sealed record ServiceMachineDetails(long Id, int BranchId, long ProviderId, string Code, string DisplayName,
    DateOnly StartDate, decimal InitialBalance, DateOnly? RetiredOn, byte[] RowVersion);
