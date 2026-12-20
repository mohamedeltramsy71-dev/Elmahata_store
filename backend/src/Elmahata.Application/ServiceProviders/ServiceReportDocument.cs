using System.Globalization;
using Elmahata.Application.Finance;
using Elmahata.Domain.ServiceProviders;

namespace Elmahata.Application.ServiceProviders;

public static class ServiceReportDocument
{
    public static FinanceReportDocument Create(ServiceProviderReport report) => new("service-providers", "تقرير شركات الخدمات",
    [
        new("الملخص", ["البند", "القيمة"],
        [
            ["الفرع", report.AllBranches ? "كل الفروع المصرح بها" : Id(report.BranchId)],
            ["معرف الشركة", Id(report.ProviderId)], ["معرف الماكينة", Id(report.MachineId)],
            ["من تاريخ العمل", Date(report.From)], ["إلى تاريخ العمل", Date(report.To)],
            ["يوم العمل الحالي", Date(report.AsOfBusinessDate)],
            ["حالة تفاصيل اليوم", report.Status is { } status ? Status(status) : "الكل"],
            ["حالة الفترة", Completeness(report.Totals)],
            ["أيام الماكينات المطلوبة", report.Totals.ExpectedMachineDays],
            ["أيام الماكينات المقفلة", report.Totals.ClosedMachineDays],
            ["أيام الماكينات المفتوحة", report.Totals.OpenMachineDays],
            ["رصيد أول الفترة", report.Totals.OpeningBalance], ["رصيد آخر الفترة", report.Totals.ClosingBalance],
            ["إجمالي التوريدات", report.Totals.TopUps], ["العكوس", report.Totals.Reversals],
            ["صافي التوريدات", report.Totals.NetTopUps], ["الاستهلاك المؤكد", report.Totals.ConfirmedConsumption],
            ["الاستهلاك النهائي", report.Totals.TotalConsumption],
        ]),
        new("الفروع", ["الفرع", "المطلوب", "المقفل", "صافي التوريد", "الاستهلاك المؤكد", "الاستهلاك النهائي"],
            report.Branches.Select(row => new object?[] { row.BranchName, row.Totals.ExpectedMachineDays, row.Totals.ClosedMachineDays,
                row.Totals.NetTopUps, row.Totals.ConfirmedConsumption, row.Totals.TotalConsumption }).ToArray()),
        new("الشركات", ["الفرع", "الشركة", "المطلوب", "المقفل", "صافي التوريد", "الاستهلاك المؤكد", "الاستهلاك النهائي"],
            report.Providers.Select(row => new object?[] { row.BranchName, row.ProviderName, row.Totals.ExpectedMachineDays, row.Totals.ClosedMachineDays,
                row.Totals.NetTopUps, row.Totals.ConfirmedConsumption, row.Totals.TotalConsumption }).ToArray()),
        new("الماكينات", ["الفرع", "الشركة", "الماكينة", "افتتاح الفترة", "رصيد نهاية الفترة", "صافي التوريد", "الاستهلاك المؤكد"],
            report.Machines.Select(row => new object?[] { row.BranchId, Id(row.ProviderId), row.MachineCode,
                row.Totals.OpeningBalance, row.Totals.ClosingBalance, row.Totals.NetTopUps, row.Totals.ConfirmedConsumption }).ToArray()),
        new("الأيام", ["الفرع", "الشركة", "الماكينة", "يوم العمل", "الحالة", "الافتتاح", "التوريد", "العكس", "الصافي", "المتبقي", "الاستهلاك"],
            report.Days.Items.Select(row => new object?[] { row.BranchId, row.ProviderName, row.MachineCode, Date(row.BusinessDate),
                Status(row.Status), row.OpeningBalance, row.TopUps, row.Reversals, row.NetTopUps, row.ClosingBalance, row.ConsumedAmount }).ToArray()),
        new("سجل العمليات", ["مرجع العملية", "الفرع", "الماكينة", "يوم العمل", "التسجيل UTC", "المنفذ", "الحركة", "المرجع", "السبب"],
            report.History.Items.DistinctBy(row => (row.OperationRowId, row.BusinessDate)).Select(row => new object?[] { Id(row.OperationRowId),
                row.BranchId, row.MachineCode, Date(row.BusinessDate), row.RecordedAtUtc, row.ActorId, Kind(row.Kind),
                row.Reference, row.Reason }).ToArray()),
        new("حركات التوريد", ["مرجع العملية", "الفرع", "الماكينة", "يوم العمل", "رقم الحركة", "المبلغ", "عكس الحركة"],
            report.History.Items.Where(row => row.TopUpId.HasValue).Select(row => new object?[] { Id(row.OperationRowId), row.BranchId,
                row.MachineCode, Date(row.BusinessDate), Id(row.TopUpId), row.SignedAmount, Id(row.ReversalOfId) }).ToArray()),
        new("إصدارات الإقفال", ["مرجع العملية", "الفرع", "الماكينة", "يوم العمل", "الإصدار", "مرجع السابق", "الافتتاح", "الصافي", "المتبقي", "الاستهلاك"],
            report.History.Items.Where(row => row.ClosureId.HasValue).Select(row => new object?[] { Id(row.OperationRowId), row.BranchId,
                row.MachineCode, Date(row.BusinessDate), row.Revision, Id(row.SupersedesId), row.OpeningBalance,
                row.NetTopUps, row.ClosingBalance, row.ConsumedAmount }).ToArray()),
    ]);

    private static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string? Id(long? id) => id?.ToString(CultureInfo.InvariantCulture);
    private static string Completeness(ServiceReportTotals totals) => !totals.HasActivity ? "لا توجد أيام تشغيل"
        : totals.IsComplete ? "مكتملة" : "إقفالات ناقصة";
    private static string Status(ServiceDayStatus status) => status switch
    {
        ServiceDayStatus.AwaitingPriorClose => "بانتظار إقفال سابق",
        ServiceDayStatus.Open => "مفتوح",
        ServiceDayStatus.Closed => "مقفل",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };
    private static string Kind(ServiceOperationKind kind) => kind switch
    {
        ServiceOperationKind.TopUp => "توريد",
        ServiceOperationKind.Reversal => "عكس توريد",
        ServiceOperationKind.CloseDay => "إقفال",
        ServiceOperationKind.Correction => "تصحيح",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
