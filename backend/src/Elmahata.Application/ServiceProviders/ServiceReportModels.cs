using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Application.Finance;
using Elmahata.Domain.ServiceProviders;

namespace Elmahata.Application.ServiceProviders;

public sealed class ServiceReportQuery
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }
    public bool AllBranches { get; init; }
    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? ProviderId { get; init; }
    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? MachineId { get; init; }
    [EnumDataType(typeof(ServiceDayStatus), ErrorMessage = ValidationMessages.EnumValue)]
    public ServiceDayStatus? Status { get; init; }
    [EnumDataType(typeof(FinancePeriod), ErrorMessage = ValidationMessages.EnumValue)]
    public FinancePeriod? Period { get; init; }
    public DateOnly? PeriodDate { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    [Range(1, 100000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;
    [Range(1, 100000, ErrorMessage = ValidationMessages.Range)]
    public int HistoryPage { get; init; } = 1;
    [Range(1, 100, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = 25;
}

public sealed record ServiceReportTotals(int ExpectedMachineDays, int ClosedMachineDays, decimal TopUps, decimal Reversals,
    decimal NetTopUps, decimal ConfirmedConsumption, decimal? TotalConsumption, decimal? OpeningBalance, decimal? ClosingBalance)
{
    public int OpenMachineDays => ExpectedMachineDays - ClosedMachineDays;
    public bool HasActivity => ExpectedMachineDays > 0;
    public bool IsComplete => HasActivity && OpenMachineDays == 0;
}

public sealed record ServiceProviderReportGroup(int BranchId, string BranchName, long ProviderId, string ProviderName,
    ServiceReportTotals Totals);

public sealed record ServiceBranchReportGroup(int BranchId, string BranchName, ServiceReportTotals Totals);

public sealed record ServiceMachineReportGroup(int BranchId, long ProviderId, long MachineId, string MachineCode, string MachineName,
    ServiceReportTotals Totals);

public sealed record ServiceReportDay(int BranchId, long ProviderId, string ProviderName, long MachineId, string MachineCode,
    string MachineName, DateOnly BusinessDate, ServiceDayStatus Status, decimal? OpeningBalance, decimal TopUps,
    decimal Reversals, decimal NetTopUps, decimal? ClosingBalance, decimal? ConsumedAmount, int? Revision);

public sealed record ServiceReportHistory(long OperationRowId, Guid OperationId, int BranchId, long ProviderId,
    long MachineId, string MachineCode, DateOnly BusinessDate, ServiceOperationKind Kind, int ActorId, DateTime RecordedAtUtc,
    string? Reference, string? Reason, long? TopUpId, decimal? SignedAmount, long? ReversalOfId,
    long? ClosureId, int? Revision, long? SupersedesId, decimal? OpeningBalance, decimal? NetTopUps,
    decimal? ClosingBalance, decimal? ConsumedAmount);

public sealed record ServiceProviderReport(int? BranchId, bool AllBranches, long? ProviderId, long? MachineId,
    ServiceDayStatus? Status, DateOnly From, DateOnly To, DateOnly AsOfBusinessDate,
    ServiceReportTotals Totals, IReadOnlyList<ServiceBranchReportGroup> Branches, IReadOnlyList<ServiceProviderReportGroup> Providers,
    IReadOnlyList<ServiceMachineReportGroup> Machines, PagedResult<ServiceReportDay> Days, PagedResult<ServiceReportHistory> History);

public sealed record ServiceReportMachineRank
{
    public long MachineId { get; init; }
    public int CodeRank { get; init; }
}
