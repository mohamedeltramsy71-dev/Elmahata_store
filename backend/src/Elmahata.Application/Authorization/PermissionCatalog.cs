using Elmahata.Domain.Identity;
using static Elmahata.Domain.Identity.PermissionAction;

namespace Elmahata.Application.Authorization;

/// <summary>The single source of truth for permissions. Codes are formatted as Page.Action.</summary>
public static class PermissionCatalog
{
    private const PermissionScope Desktop = PermissionScope.Desktop;
    private const PermissionScope Web = PermissionScope.Web;

    // Must be declared before All, which uses it while being initialized.
    private static readonly PermissionAction[] Crud = [View, Create, Update, Delete];

    public static IReadOnlyList<PermissionDefinition> All { get; } =
        [.. DesktopPermissions(), .. WebPermissions()];

    private static List<PermissionDefinition> DesktopPermissions() =>
    [
        Custom("Administration", "Users", "Manage", "إدارة الموظفين والصلاحيات", ownerOnly: true),
        .. Screen(Desktop, "Administration", "Settings", "الإعدادات", View, Update),
        new("ActivityLogs.View", Desktop, "Administration", "ActivityLogs", View, "عرض سجل النشاط", true),
        .. Screen(Desktop, "Operations", "Terminals", "أجهزة الكاشير", View),
        Custom("Operations", "Terminals", "Manage", "تسجيل وتعديل أجهزة الكاشير", ownerOnly: true),
        .. Screen(Desktop, "Operations", "Shifts", "الورديات", View),
        Custom("Operations", "Shifts", "Open", "فتح وردية"),
        Custom("Operations", "Shifts", "Close", "إغلاق الوردية"),
        Custom("Operations", "Shifts", "CloseAny", "إغلاق وردية موظف آخر", ownerOnly: true),
        Custom("Operations", "Printing", "Use", "استخدام إعدادات الطباعة"),

        .. Screen(Desktop, "Products", "Products", "المنتجات", [.. Crud, Print]),
        Custom("Products", "Products", "ChangePrice", "تعديل سعر البيع والحد الأدنى"),
        Custom("Products", "Products", "ViewCost", "رؤية التكلفة والأرباح"),
        .. Screen(Desktop, "Products", "Categories", "الفئات", Crud),
        .. Screen(Desktop, "Products", "Brands", "الماركات", Crud),
        .. Screen(Desktop, "Products", "ProductDiscounts", "خصومات المنتجات", [.. Crud, Approve]),
        .. Screen(Desktop, "Products", "VariantAttributes", "خصائص المتغيرات", View),
        Custom("Products", "VariantAttributes", "Manage", "إدارة خصائص المتغيرات وقيمها"),
        Custom("Products", "Imports", "Run", "استيراد من Excel واعتماده", ownerOnly: true),

        .. Screen(Desktop, "Purchasing", "Suppliers", "الموردين", [.. Crud, Print, Export]),
        Custom("Purchasing", "Suppliers", "ViewIdentity", "عرض بطاقة الفرد البائع", ownerOnly: true),
        .. Screen(Desktop, "Purchasing", "SupplierAccounts", "حسابات الموردين", View),
        Custom("Purchasing", "SupplierAccounts", "Adjust", "تسوية يدوية لحساب مورد", ownerOnly: true),
        .. Screen(Desktop, "Purchasing", "SupplierPayments", "دفعات الموردين", View, Create),
        Custom("Purchasing", "SupplierPayments", "Void", "إبطال دفعة مورد"),
        .. Screen(Desktop, "Purchasing", "Purchases", "فواتير الشراء", [.. Crud, Print]),
        Custom("Purchasing", "Purchases", "Cancel", "إلغاء فاتورة شراء"),
        .. Screen(Desktop, "Purchasing", "PurchaseReturns", "مرتجعات الشراء", View, Create, Print),

        .. Screen(Desktop, "Inventory", "Stock", "المخزون", View, Create, Update),
        Custom("Inventory", "Stock", "Adjust", "تعديل كمية المخزون"),
        Custom("Inventory", "Stock", "Transfer", "النقل بين البضاعة والمخزون"),
        .. Screen(Desktop, "Inventory", "SerialUnits", "الأرقام التسلسلية", View),
        Custom("Inventory", "SerialUnits", "Manage", "إدارة الأرقام التسلسلية"),
        .. Screen(Desktop, "Inventory", "Stocktake", "الجرد", View, Create, Approve),

        .. Screen(Desktop, "Sales", "Sales", "المبيعات", View, Create, Print),
        Custom("Sales", "Sales", "SellBelowMinPrice", "البيع بأقل من الحد الأدنى", ownerOnly: true),
        Custom("Sales", "Sales", "SellBeyondStock", "البيع بما يتجاوز الرصيد", ownerOnly: true),
        .. Screen(Desktop, "Sales", "SalesReturns", "مرتجعات البيع", View, Create, Print),
        .. Screen(Desktop, "Sales", "Invoices", "الفواتير", View, Print, Export),
        Custom("Sales", "Invoices", "EditApproved", "تعديل فاتورة معتمدة"),
        Custom("Sales", "Invoices", "CancelApproved", "إلغاء فاتورة معتمدة"),
        Custom("Sales", "Discounts", "Apply", "منح خصم على الفاتورة"),
        .. Screen(Desktop, "Sales", "PaymentMethods", "طرق الدفع", Crud),
        .. Screen(Desktop, "Sales", "Warranties", "الضمان", View, Print),

        .. Screen(Desktop, "Customers", "Customers", "العملاء", [.. Crud, Print]),
        .. Screen(Desktop, "Customers", "CustomerPayments", "دفعات العملاء", View, Create),
        Custom("Customers", "Customers", "ViewStatement", "عرض كشف حساب العميل"),
        Custom("Customers", "CustomerPayments", "Refund", "رد رصيد العميل"),
        Custom("Customers", "CustomerPayments", "Void", "إبطال سند تحصيل العميل"),

        .. Screen(Desktop, "Shipping", "ShippingCompanies", "شركات الشحن", Crud),
        .. Screen(Desktop, "Shipping", "ShippingRates", "أسعار الشحن", View, Update),
        .. Screen(Desktop, "Shipping", "ShippingOrders", "الشحنات", View, Update, Approve),

        Custom("Shipping", "ShippingOrders", "ConfirmCollection", "إثبات التحصيل عند التسليم"),
        Custom("Shipping", "ShippingOrders", "CloseWeb", "إلغاء شحنة الموقع وتأكيد مرتجعها"),
        Custom("Shipping", "ShippingOrders", "AssignRefusalLoss", "تحديد من يتحمل تكلفة رفض الشحنة", ownerOnly: true),
        .. Screen(Desktop, "Shipping", "CarrierSettlements", "تسويات شركات الشحن", Create),
        Custom("Shipping", "CarrierSettlements", "Reverse", "عكس تسوية شركة الشحن"),
        .. Screen(Desktop, "Shipping", "CarrierStatements", "كشوف شركات الشحن", View, Export),

        .. Screen(Desktop, "Finance", "Cashbox", "الخزنة", View, Create),
        .. Screen(Desktop, "Finance", "Expenses", "المصاريف", Crud),
        .. Screen(Desktop, "Finance", "Employees", "مرتبات الموظفين", Crud),
        Custom("Finance", "Cashbox", "Activate", "تفعيل الحسابات المالية للفرع"),
        Custom("Finance", "Cashbox", "ManageAccounts", "إدارة الأدراج والمحافظ"),
        Custom("Finance", "Cashbox", "Reconcile", "تسوية فروق جرد الدرج"),
        Custom("Finance", "Cashbox", "Transfer", "تحويل الأموال بين الحسابات"),
        Custom("Finance", "Cashbox", "UseOtherDrawer", "التعامل مع درج كاشير آخر داخل الفرع"),
        Custom("Finance", "Cashbox", "Reverse", "عكس حركة مالية"),
        Custom("Finance", "Expenses", "ManageCategories", "إدارة تصنيفات المصروفات"),
        Custom("Finance", "Expenses", "Reverse", "عكس مصروف"),
        Custom("Finance", "Employees", "ManageSalary", "تحديد الراتب ويوم الاستحقاق"),
        Custom("Finance", "Employees", "Advance", "صرف سلفة للموظف"),
        Custom("Finance", "Employees", "ReverseAdvance", "عكس سلفة الموظف"),
        Custom("Finance", "Payroll", "View", "عرض الرواتب واستحقاقات الموظفين"),
        Custom("Finance", "Payroll", "Approve", "اعتماد استحقاق الراتب"),
        Custom("Finance", "Payroll", "Pay", "صرف الراتب"),
        Custom("Finance", "Payroll", "ReversePayment", "عكس دفعة راتب"),
        Custom("Reports", "Reports", "Promotions", "عرض تقارير العروض والقسائم"),
        Custom("Reports", "Reports", "Shipping", "عرض تقارير الشحن"),
        Custom("Reports", "Reports", "Finance", "عرض تقارير حركة الأموال"),
        Custom("Reports", "Reports", "Employees", "عرض تقارير مدفوعات الموظفين"),
        .. Screen(Desktop, "Finance", "ServiceProviders", "شركات الخدمات", Crud),
        Custom("Finance", "ServiceProviders", "TopUp", "تسجيل توريد ماكينة خدمة"),
        Custom("Finance", "ServiceProviders", "CloseDay", "إقفال يوم ماكينة خدمة"),
        Custom("Finance", "ServiceProviders", "Correct", "تصحيح حركة ماكينة خدمة"),
        Custom("Reports", "Reports", "ServiceProviders", "عرض تقارير شركات الخدمات"),

        .. Screen(Desktop, "Reports", "Reports", "التقارير", View, Print, Export),
        Custom("Reports", "Reports", "ViewProfit", "رؤية الأرباح"),
        Custom("Reports", "Reports", "Products", "تقارير المنتجات"),
        Custom("Reports", "Reports", "Suppliers", "تقارير الموردين"),
    ];

    private static List<PermissionDefinition> WebPermissions() =>
    [
        .. Screen(Web, "Website", "WebDashboard", "لوحة تحكم الموقع", View),
        .. Screen(Web, "Website", "WebReports", "تقارير الموقع", View),
        .. Screen(Web, "Website", "WebProducts", "منتجات الموقع", Crud),
        .. Screen(Web, "Website", "WebCategories", "أقسام الموقع", Crud),
        .. Screen(Web, "Website", "WebDiscounts", "خصومات الموقع", [.. Crud, Approve]),
        .. Screen(Web, "Website", "Coupons", "القسايم", [.. Crud, Approve]),
        new("Coupons.Distribute", Web, "Website", "Coupons", Special, "توزيع القسائم"),
        .. Screen(Web, "Website", "Offers", "العروض", [.. Crud, Approve]),
        .. Screen(Web, "Website", "WebPages", "صفحات الموقع", Crud),
        .. Screen(Web, "Website", "WebContact", "رسائل الموقع", View, Update),
        .. Screen(Web, "Website", "Videos", "الفيديوهات", Crud),
        .. Screen(Web, "Website", "WebOrders", "طلبات الموقع", View, Update, Approve),
        .. Screen(Web, "Website", "WebReturns", "مرتجعات الموقع", View, Create),
        .. Screen(Web, "Website", "WebRefunds", "رد مبالغ الموقع", View),
        new("WebRefunds.Pay", Web, "Website", "WebRefunds", Special, "إثبات صرف رد مبلغ الموقع"),
        new("WebRefunds.ResolveRefusal", Web, "Website", "WebRefunds", Special, "تسوية خسارة رفض شحنة الموقع", true),
        .. Screen(Web, "Website", "WebPaymentProofs", "إثباتات دفع الموقع", View, Update, Approve),
        .. Screen(Web, "Website", "Deliveries", "التوصيل", View, Approve),
        new("Deliveries.ConfirmCollection", Web, "Website", "Deliveries", Special, "إثبات التحصيل عند تسليم طلب الموقع"),
        .. Screen(Web, "Website", "Reviews", "التقييمات", View, Delete),
    ];

    private static IEnumerable<PermissionDefinition> Screen(
        PermissionScope scope,
        string module,
        string page,
        string pageNameAr,
        params PermissionAction[] actions) =>
        actions.Select(action => new PermissionDefinition(
            $"{page}.{action}",
            scope,
            module,
            page,
            action,
            $"{VerbAr(action)} {pageNameAr}"));

    // Special actions exist only in the desktop application.
    private static PermissionDefinition Custom(
        string module,
        string page,
        string name,
        string nameAr,
        bool ownerOnly = false) =>
        new($"{page}.{name}", Desktop, module, page, Special, nameAr, ownerOnly);

    private static string VerbAr(PermissionAction action) => action switch
    {
        View => "عرض",
        Create => "إضافة",
        Update => "تعديل",
        Delete => "حذف",
        Print => "طباعة",
        Export => "تصدير",
        Approve => "اعتماد",
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, "The action has no standard name."),
    };
}
