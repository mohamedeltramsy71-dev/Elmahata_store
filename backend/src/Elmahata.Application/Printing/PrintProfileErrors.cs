using Elmahata.Application.Common;

namespace Elmahata.Application.Printing;

public static class PrintProfileErrors
{
    private const string InvalidRequest = "البيانات المرسلة غير صحيحة.";

    public static Error NotFound { get; } = Error.NotFound("القالب غير موجود.");

    public static Error NoLogo { get; } = Error.NotFound("لا يوجد لوجو لهذا القالب.");

    public static Error NameTaken { get; } = Error.Conflict(
        "يوجد قالب آخر بنفس الاسم والنوع في هذا الفرع.",
        ErrorCodes.PrintProfileNameTaken);

    public static Error IsDefault { get; } = Error.Conflict(
        "لا يمكن حذف أو إيقاف القالب الافتراضي. اجعل قالباً آخر افتراضياً أولاً.",
        ErrorCodes.PrintProfileIsDefault);

    public static Error Inactive { get; } = Error.Conflict(
        "القالب موقوف، فلا يمكن جعله افتراضياً.",
        ErrorCodes.PrintProfileInactive);

    public static Error InUse { get; } = Error.Conflict(
        "القالب مستخدم في طابعة جهاز. غيّر قالب الجهاز أولاً.",
        ErrorCodes.PrintProfileInUse);

    public static Error BranchUnavailable { get; } = Field("branchId", "الفرع غير موجود.");

    public static Error NotReceipt { get; } = Field("profile", "اللوجو للإيصال فقط.");

    public static Error LogoMissing { get; } = Field("file", "ارفع ملف الصورة.");

    public static Error LogoTooLarge { get; } = Field("file", "حجم اللوجو يجب ألا يزيد على 200 كيلوبايت.");

    public static Error LogoNotImage { get; } = Field("file", "اللوجو يجب أن يكون صورة PNG أو JPEG.");

    public static Error LogoRequired { get; } = Field(
        "receipt.showLogo",
        "ارفع اللوجو أولاً ثم فعّل إظهاره.");

    public static Error MissingLabelSettings { get; } = Field(
        "barcodeLabel",
        "إعدادات الملصق مطلوبة لقالب الملصق.");

    public static Error MissingReceiptSettings { get; } = Field(
        "receipt",
        "إعدادات الإيصال مطلوبة لقالب الإيصال.");

    public static Error LabelSettingsOnReceipt { get; } = Field(
        "barcodeLabel",
        "إعدادات الملصق لا تناسب قالب الإيصال.");

    public static Error ReceiptSettingsOnLabel { get; } = Field(
        "receipt",
        "إعدادات الإيصال لا تناسب قالب الملصق.");

    public static Error LabelHeightMissing { get; } = Field(
        "heightMm",
        "ارتفاع الملصق مطلوب.");

    private static Error Field(string name, string message) =>
        Error.ValidationFields(
            new Dictionary<string, string[]> { [name] = [message] },
            InvalidRequest);
}
