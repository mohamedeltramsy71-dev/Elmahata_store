using System.Globalization;
using Elmahata.Domain.Finance;

namespace Elmahata.Application.Finance;

public interface IFinanceReportFiles
{
    byte[] Excel(FinanceReportDocument document);
    byte[] Pdf(FinanceReportDocument document);
}

public sealed record FinanceReportSection(string Title, string[] Headers, object?[][] Rows);

public sealed record FinanceReportDocument(string Name, string Title, FinanceReportSection[] Sections)
{
    public static FinanceReportDocument From(FinanceMovementsReport report) => new("finance-movements", "حركة الأدراج والمحافظ",
    [
        Summary([.. Period(report.BranchId, report.FromUtc, report.ToUtcExclusive), ["الداخل", report.Inflow],
            ["الخارج", report.Outflow], ["صافي الحركة", report.NetMovement], ["صافي حركة تسويات الشحن", report.CarrierSettlementNet], ["عدد القيود", report.Entries.TotalCount]]),
        new("الحركات", ["التوقيت UTC", "الحساب", "نوع الحساب", "الحركة", "الدور", "رقم السند", "المبلغ", "معرّف المنفّذ", "المراجع"],
            report.Entries.Items.Select(r => new object?[]
            {
                r.OccurredAtUtc, $"{r.AccountName} ({Id(r.AccountId)})", r.AccountKind == AccountKind.Drawer ? "درج" : "محفظة",
                Movement(r.Kind), Role(r.Role), r.Number, r.SignedAmount, Id(r.ActorId), MovementReferences(r),
            }).ToArray()),
    ]);

    public static FinanceReportDocument From(FinanceCutoverReport report) => new("finance-cutover-history", "الحركة قبل التفعيل وبعده",
    [
        Summary([.. Period(report.BranchId, report.FromUtc, report.ToUtcExclusive), ["وقت التفعيل UTC", report.ActivatedAtUtc],
            ["الأرصدة الافتتاحية المسجلة", report.OpeningFunding], ["الداخل التشغيلي من الدفتر", report.LedgerOperatingInflow],
            ["الخارج من الدفتر", report.Ledger.Outflow], ["عدد السندات القديمة", report.LegacyEntries.TotalCount],
            ["عدد قيود الدفتر", report.Ledger.Entries.TotalCount]]),
        new("السندات القديمة", ["التوقيت UTC", "الحركة", "رقم السند", "معرّف السند", "طريقة الدفع", "المبلغ", "معرّف الوردية", "جهاز الدرج"],
            report.LegacyEntries.Items.Select(r => new object?[]
            {
                r.OccurredAtUtc, r.Source switch
                {
                    LegacyFinanceSource.CustomerPayment => "سند عميل",
                    LegacyFinanceSource.SupplierPayment => "سند مورد",
                    _ => "إبطال سند مورد",
                },
                r.Number, Id(r.PaymentId), $"{r.PaymentMethodKind} ({Id(r.PaymentMethodId)})", r.SignedAmount,
                Id(r.ShiftId), r.DrawerTerminalId is int terminal ? Id(terminal) : "غير معيّن",
            }).ToArray()),
        From(report.Ledger).Sections[1] with { Title = "قيود دفتر الأموال" },
    ]);

    public static FinanceReportDocument From(EmployeeFinanceReport report) => new("finance-employees", "حركات الموظفين",
    [
        Summary([.. Period(report.BranchId, report.FromUtc, report.ToUtcExclusive), ["السلف المصروفة", report.Totals.AdvancesPaid],
            ["السلف المرتجعة", report.Totals.AdvancesReturned], ["إجمالي الرواتب المعتمدة", report.Totals.GrossSalaryApproved],
            ["خصم السلف", report.Totals.AdvanceDeducted], ["الرواتب المصروفة", report.Totals.PayrollPaid],
            ["دفعات المرتب المرتجعة", report.Totals.PayrollReturned], ["عدد الحركات", report.Entries.TotalCount]]),
        new("الحركات", ["التوقيت UTC", "الموظف", "الحركة", "معرّف المستند", "معرّف القيد", "استحقاق المرتب", "المبلغ", "خصم السلف", "معرّف المنفّذ"],
            report.Entries.Items.Select(r => new object?[]
            {
                r.OccurredAtUtc, $"{r.EmployeeName} ({Id(r.EmployeeId)})", EmployeeEvent(r.Kind), Id(r.DocumentId),
                Id(r.TransactionId), Id(r.PayrollRunId), r.Amount, r.AdvanceDeducted, Id(r.ActorId),
            }).ToArray()),
    ]);

    public static FinanceReportDocument From(FinanceProfitReport report) => new("finance-profit", "تقرير الأرباح",
    [
        Summary([.. Period(report.BranchId, report.FromUtc, report.ToUtcExclusive), ["معرّف القسم", Id(report.CategoryId)],
            ["معرّف البائع", Id(report.CashierId)], ["صافي مبيعات البضاعة", report.NetGoodsSales],
            ["صافي رسوم التوصيل", report.NetDeliveryFees], ["رسوم الشحن المعترف بها", report.Shipping?.RecognizedDeliveryFees],
            ["رسوم الشحن المردودة بعد التسليم", report.Shipping?.RefundedDeliveryFees], ["تكلفة الرفض المحمّلة", report.Shipping?.RefusalCharges],
            ["تكلفة الذهاب", report.Shipping?.OutboundCosts], ["تكلفة الرجوع", report.Shipping?.ReturnCosts],
            ["الرسوم المعلقة آخر الفترة", report.Shipping?.PendingDeliveryFees], ["صافي أثر الشحن", report.Shipping?.NetImpact],
            ["التكلفة المعلومة", report.KnownCostOfGoods],
            ["صافي مبيعات بضاعة الموقع", report.Web?.NetGoodsSales], ["صافي تكلفة بضاعة الموقع", report.Web?.KnownNetCost],
            ["صافي أثر الموقع قبل مصروفات الفرع", report.Web?.Contribution],
            ["أقسام بتكلفة مجهولة", report.CategoriesWithUnknownCost], ["مجمل الربح", report.GrossProfit],
            ["مصروفات الفرع", report.BranchExpenses], ["صافي الربح", report.NetProfit], ["هامش صافي الربح %", report.NetMarginPercent]]),
        new("الأقسام", ["معرّف القسم", "المبيعات", "المرتجعات", "الإلغاءات", "صافي المبيعات", "صافي الكمية", "التكلفة المعلومة", "تكلفة مجهولة", "مجمل الربح"],
            report.Categories.Select(r => new object?[]
            {
                Id(r.CategoryId), r.SalesAmount, r.ReturnAmount, r.CancellationAmount, r.NetGoodsAmount, r.NetQuantity,
                r.KnownNetCost, r.HasUnknownCost ? "نعم" : "لا", r.GrossProfit,
            }).ToArray()),
    ]);

    public static FinanceReportDocument From(FinanceInventoryReport report) => new("finance-inventory", "تقييم المخزون",
    [
        Summary([["معرّف الفرع", Id(report.BranchId)], ["وقت التقييم UTC", report.ValuedAtUtc],
            ["كمية التالف", report.DamagedQuantity], ["القيمة المسجلة للتالف", report.DamagedRecordedValue]]),
        new("المخزون", ["الموقع", "الكمية", "المحجوز", "الكمية السالبة", "كمية مجهولة التكلفة", "القيمة المعلومة"],
            [Stock("البضاعة", report.Goods), Stock("المخزن", report.Storage)]),
    ]);

    public static FinanceReportDocument From(FinanceBalanceReport report) => new("finance-balances", "المديونيات والأرصدة الدائنة",
    [
        Summary([["معرّف الفرع", Id(report.BranchId)], ["حتى يوم العمل", report.AsOf?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)],
            ["نهاية الفترة UTC (حصرية)", report.ToUtcExclusive], ["وقت القراءة UTC", report.ReadAtUtc],
            ["مديونيات العملاء", report.CustomerReceivables], ["أرصدة العملاء الدائنة", report.CustomerCredits],
            ["مديونيات الموردين", report.SupplierPayables], ["أرصدة الموردين الدائنة", report.SupplierCredits],
            ["مستحقات على شركات الشحن", report.CarrierReceivables], ["مستحقات لشركات الشحن", report.CarrierPayables],
            ["تحصيل مفوض غير محسوم", report.DelegatedCodOutstanding]]),
    ]);

    private static FinanceReportSection Summary(object?[][] rows) => new("الملخص", ["البند", "القيمة"], rows);

    private static object?[][] Period(int branch, DateTime? from, DateTime? to) =>
        [["معرّف الفرع", Id(branch)], ["بداية الفترة UTC", from], ["نهاية الفترة UTC (حصرية)", to]];

    private static object?[] Stock(string name, StockValueSummary stock) =>
        [name, stock.Quantity, stock.ReservedQuantity, stock.NegativeQuantity, stock.UnknownCostQuantity, stock.KnownValue];

    private static string? Id(long? id) => id?.ToString(CultureInfo.InvariantCulture);

    private static string MovementReferences(FinanceMovementRow row)
    {
        string?[] values = [$"القيد {Id(row.EntryId)} · السند {Id(row.TransactionId)}",
            row.ShiftId.HasValue ? $"الوردية {Id(row.ShiftId)}" : null,
            row.PaymentMethodId.HasValue ? $"طريقة الدفع {Id(row.PaymentMethodId)}" : null,
            row.ReversalOfId.HasValue ? $"عكس السند {Id(row.ReversalOfId)}" : null,
            row.CustomerPaymentId.HasValue ? $"سند عميل {Id(row.CustomerPaymentId)}" : null,
            row.SupplierPaymentId.HasValue ? $"سند مورد {Id(row.SupplierPaymentId)}" : null,
            row.CarrierSettlementNumber is { } settlement ? $"سند الشحن {settlement}" : null, row.Reference, row.Reason];
        return string.Join(" · ", values.Where(v => !string.IsNullOrWhiteSpace(v)));
    }

    private static string Movement(MoneyTransactionKind kind) => kind switch
    {
        MoneyTransactionKind.Opening => "افتتاحي",
        MoneyTransactionKind.Deposit => "إيداع",
        MoneyTransactionKind.Withdrawal => "سحب",
        MoneyTransactionKind.Transfer => "تحويل",
        MoneyTransactionKind.CustomerPayment => "سند عميل",
        MoneyTransactionKind.SupplierPayment => "سند مورد",
        MoneyTransactionKind.DirectExpense => "مصروف مباشر",
        MoneyTransactionKind.EmployeeAdvance => "سلفة موظف",
        MoneyTransactionKind.PayrollPayment => "دفعة مرتب",
        MoneyTransactionKind.CarrierSettlement => "تسوية شركة شحن",
        MoneyTransactionKind.WebReceipt => "قبض طلب موقع",
        MoneyTransactionKind.WebRefund => "صرف رد طلب موقع",
        MoneyTransactionKind.CountAdjustment => "تسوية جرد",
        MoneyTransactionKind.Reversal => "عكس",
        MoneyTransactionKind.FeeRefund => "رد رسوم",
        _ => kind.ToString(),
    };

    private static string Role(EntryRole role) => role switch
    {
        EntryRole.Receipt => "قبض",
        EntryRole.Payment => "صرف",
        EntryRole.TransferOut => "تحويل صادر",
        EntryRole.TransferIn => "تحويل وارد",
        EntryRole.Fee => "رسوم",
        EntryRole.Reversal => "عكس",
        EntryRole.FeeRefund => "رد رسوم",
        _ => role.ToString(),
    };

    private static string EmployeeEvent(EmployeeFinanceEvent kind) => kind switch
    {
        EmployeeFinanceEvent.Advance => "صرف سلفة",
        EmployeeFinanceEvent.AdvanceReversed => "عكس سلفة",
        EmployeeFinanceEvent.PayrollApproved => "اعتماد مرتب",
        EmployeeFinanceEvent.PayrollPayment => "دفعة مرتب",
        EmployeeFinanceEvent.PayrollPaymentReversed => "عكس دفعة مرتب",
        _ => kind.ToString(),
    };
}
