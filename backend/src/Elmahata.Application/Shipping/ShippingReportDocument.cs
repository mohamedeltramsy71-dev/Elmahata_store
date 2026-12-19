using System.Globalization;
using Elmahata.Application.Finance;
using Elmahata.Domain.Shipping;

namespace Elmahata.Application.Shipping;

public static class ShippingReportDocument
{
    public static FinanceReportDocument Create(ShippingReport report) => new("shipping", "تقرير الشحن",
    [
        new("الفلاتر", ["البند", "القيمة"],
        [
            ["الفرع", report.BranchId], ["شركة الشحن", report.CompanyId], ["المحافظة", report.GovernorateId],
            ["من تاريخ إنشاء", Date(report.FromDate)], ["إلى تاريخ إنشاء", Date(report.ToDate)],
            ["حالة الشحنة", report.Status is { } status ? Status(status) : "الكل"],
            ["حالة التسوية", report.Settlement switch
            {
                ShippingSettlementFilter.Unposted => "بدون حركة مثبتة",
                ShippingSettlementFilter.Outstanding => "رصيد مفتوح",
                ShippingSettlementFilter.Settled => "مسوّاة",
                _ => "الكل",
            }],
            ["عدد الشحنات", report.Shipments.TotalCount],
        ]),
        new("حالات الشحنات", ["الشركة", "عدد الشحنات", "قيد النقل", "مسلّمة برصيد مفتوح", "تنتظر العودة", "تحت الفحص"],
            report.Companies.Select(row => new object?[] { row.CompanyName, row.Shipments, row.InTransit,
                row.DeliveredOutstanding, row.AwaitingReturn, row.Inspecting }).ToArray()),
        new("حركة الشركات", ["الشركة", "مقبوض المحل", "التحصيل المتوقع", "تحصيل المندوب", "تكاليف الشركة", "تكلفة شحنات الرفض", "صافي قيود التسوية", "الرصيد المفتوح"],
            report.Companies.Select(row => new object?[] { row.CompanyName, row.PaidAtDispatch, row.CodExpected,
                row.CodCollected, row.CarrierFees, row.RefusalFees, row.SettlementAdjustment, row.OpenBalance }).ToArray()),
        new("الشحنات", ["الشحنة", "الفاتورة", "تاريخ الإنشاء UTC", "الشركة", "المحافظة", "الحالة", "التحصيل المتوقع", "المحصّل", "الرسوم", "الرصيد المفتوح"],
            report.Shipments.Items.Select(row => new object?[] { row.Number, row.InvoiceNumber, row.CreatedAtUtc,
                row.CompanyName, row.Governorate, Status(row.Status), row.CodExpected, row.CodCollected, row.CarrierFees, row.OpenBalance }).ToArray()),
    ]);

    public static FinanceReportDocument Create(CarrierStatement statement) => new($"carrier-{statement.CompanyId}", "كشف شركة الشحن",
    [
        new("الملخص", ["البند", "القيمة"],
        [
            ["شركة الشحن", statement.CompanyName], ["الفرع", statement.BranchId],
            ["من تاريخ الحركة", Date(statement.FromDate)], ["إلى تاريخ الحركة", Date(statement.ToDate)],
            ["رصيد أول الفترة", statement.Totals.OpeningBalance], ["رصيد آخر الفترة", statement.Totals.ClosingBalance],
            ["الرصيد الحالي", statement.Totals.CurrentBalance], ["تحصيل المندوب", statement.Totals.CodCollected],
            ["رسوم الذهاب", statement.Totals.OutboundFees], ["رسوم الرجوع", statement.Totals.ReturnFees],
            ["صافي قيود التسوية", statement.Totals.SettlementAdjustment], ["توريدات الشركة", statement.Totals.CashReceived],
            ["مدفوعات للشركة", statement.Totals.CashPaid], ["سندات المقاصة بصافي صفر", statement.Totals.OffsetCount],
        ]),
        new("حركة الحساب", ["التوقيت UTC", "الشحنة", "الحركة", "المبلغ", "الرصيد بعد الحركة", "معرّف التسوية"],
            statement.Entries.Items.Select(row => new object?[] { row.OccurredAtUtc, row.ShippingNumber,
                EntryLabel(row.Kind), row.SignedAmount, row.BalanceAfter, Id(row.SettlementId) }).ToArray()),
        new("أرصدة الشحنات الحالية", ["الشحنة", "الفاتورة", "الحالة", "التحصيل المتوقع", "المحصّل", "الرصيد المفتوح"],
            statement.Shipments.Items.Select(row => new object?[] { row.ShippingNumber, row.SaleInvoiceNumber,
                Status(row.Status), row.CodExpected, row.CodCollected, row.OpenBalance }).ToArray()),
    ]);

    private static string Date(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "الكل";
    private static string? Id(long? id) => id?.ToString(CultureInfo.InvariantCulture);

    private static string Status(ShippingStatus value) => value switch
    {
        ShippingStatus.Ready => "جاهزة",
        ShippingStatus.Dispatched => "قيد النقل",
        ShippingStatus.Delivered => "مسلّمة",
        ShippingStatus.ReturnInTransit => "تنتظر العودة",
        ShippingStatus.Inspecting => "تحت الفحص",
        ShippingStatus.Returned => "مرتجعة",
        ShippingStatus.Cancelled => "ملغاة",
        _ => value.ToString(),
    };

    private static string EntryLabel(CarrierEntryKind value) => value switch
    {
        CarrierEntryKind.CodCollected => "تحصيل المندوب",
        CarrierEntryKind.OutboundFee => "رسوم الذهاب",
        CarrierEntryKind.ReturnFee => "رسوم الرجوع",
        CarrierEntryKind.Settlement => "تسوية",
        CarrierEntryKind.SettlementReversal => "عكس تسوية",
        _ => value.ToString(),
    };
}
