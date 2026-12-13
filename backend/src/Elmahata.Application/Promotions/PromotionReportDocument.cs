using Elmahata.Application.Finance;

namespace Elmahata.Application.Promotions;

public static class PromotionReportDocument
{
    public static FinanceReportDocument Create(PromotionReport report) => new("promotions", "تقرير العروض والقسائم",
    [
        new("الملخص", ["البند", "القيمة"],
        [
            ["الفرع", report.BranchId],
            ["من UTC", report.FromUtc],
            ["إلى UTC (حصري)", report.ToUtcExclusive],
            ["الخصم الصادر", report.IssuedDiscount],
            ["الخصم المعكوس", report.ReturnedDiscount],
            ["الخصم المتبقي", report.RemainingDiscount],
            ["صافي حركة البضاعة المتتبعة", report.TrackedGoodsNet],
        ]),
        new("حسب الحملة والقناة", ["الفرع", "القناة", "المصدر", "العرض", "القسيمة", "الصادر", "المعكوس", "المتبقي"],
            report.Groups.Select(row => new object?[]
            {
                row.BranchId, row.Channel.ToString(), row.Source.ToString(), row.PromotionId, row.CouponId,
                row.IssuedDiscount, row.ReturnedDiscount, row.RemainingDiscount,
            }).ToArray()),
        new("بنود الخصم", ["مستند", "بند", "منتج", "المصدر", "اسم الخصم", "إصدار العرض", "إصدار القسيمة", "الصادر", "المعكوس", "المتبقي"],
            report.Allocations.Items.Select(row => new object?[]
            {
                row.PriceDocumentId, row.PriceLineId, row.VariantId, row.Source.ToString(), row.Title, row.PromotionVersionId,
                row.CouponVersionId, row.IssuedDiscount, row.ReturnedDiscount, row.RemainingDiscount,
            }).ToArray()),
        new("حالات الاستخدام", ["استخدام", "مستند", "فرع", "قناة", "عرض", "قسيمة", "الحالة", "آخر حدث UTC", "مهلة الحجز UTC"],
            report.Uses.Items.Select(row => new object?[]
            {
                row.Id, row.PriceDocumentId, row.BranchId, row.Channel.ToString(), row.PromotionId, row.CouponId,
                row.Status.ToString(), row.LastEventAtUtc, row.ReservedUntilUtc,
            }).ToArray()),
    ]);
}
