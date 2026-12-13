using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;

namespace Elmahata.Application.Finance;

public class SalaryTermRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    public DateOnly? EffectiveMonth { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal? MonthlySalary { get; init; }

    [Range(1, 31, ErrorMessage = ValidationMessages.Range)]
    public int PayDay { get; init; }
}

public sealed class CreateEmployeeRequest : SalaryTermRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int UserId { get; init; }
}

public sealed record EmployeeDetails(int Id, int UserId, string Name, bool IsActive);

public sealed record SalaryTermDetails(long Id, int EmployeeId, int BranchId, DateOnly EffectiveMonth,
    decimal MonthlySalary, int PayDay, int CreatedById, DateTime CreatedAtUtc);
