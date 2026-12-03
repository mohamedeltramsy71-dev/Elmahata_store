namespace Elmahata.Application.Common;

/// <summary>
/// Messages of the validation attributes. Every attribute names one, so that the user reads
/// Arabic. A message without Arabic text is replaced with a general one.
/// </summary>
public static class ValidationMessages
{
    public const string Required = "هذا الحقل مطلوب.";
    public const string MaxLength = "الحد الأقصى {1} حرفاً.";
    public const string Range = "القيمة المسموحة من {1} إلى {2}.";
    public const string MinItems = "اختر عنصراً واحداً على الأقل.";
    public const string CashAmount =
        "اكتب مبلغاً من صفر إلى مليار، بخانتين عشريتين على الأكثر.";
    public const string Millimeters =
        "اكتب مقاساً بالمليمتر أكبر من صفر وحتى 1000، بخانتين عشريتين على الأكثر.";
    public const string MillimetersOrZero =
        "اكتب مقاساً بالمليمتر من صفر إلى 1000، بخانتين عشريتين على الأكثر.";
    public const string EnumValue = "القيمة المختارة غير صحيحة.";
    public const string Email = "البريد الإلكتروني غير صحيح.";
    public const string DateTimeWithZone =
        "اكتب التاريخ والوقت مع المنطقة الزمنية، مثل 2026-01-05T10:00:00Z.";
}
