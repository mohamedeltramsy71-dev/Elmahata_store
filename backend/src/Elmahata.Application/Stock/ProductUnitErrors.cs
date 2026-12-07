using Elmahata.Application.Common;

namespace Elmahata.Application.Stock;

public static class ProductUnitErrors
{
    public static Error NoUnits { get; } = Error.Validation("لازم يكون فيه جهاز واحد على الأقل.");

    public static Error TooManyUnits { get; } = Error.Validation("الحد الأقصى 500 جهاز في الطلب الواحد.");

    public static Error NotSerialTracked { get; } = Error.Validation(
        "الصنف ده مش متتبّع بالسيريال، سجّله بحركة كمية عادية.");

    public static Error InvalidCondition { get; } = Error.Validation("حالة الجهاز لازم تكون جديد أو مستعمل.");

    public static Error NotesTooLong { get; } = Error.Validation("ملاحظات حالة الجهاز لا تزيد عن 500 حرف.");

    public static Error InvalidSerial(string value) => Error.Validation(
        $"الرقم '{value}' غير صحيح: الـ IMEI لازم يكون 15 رقم ويعدّي فحص Luhn، والسيريال لا يزيد عن 40 حرف.");

    public static Error SameSerials(string value) => Error.Validation(
        $"الرقم الأول والتاني للجهاز لازم يختلفوا: '{value}'.");

    public static Error RepeatedSerial(string value) => Error.Validation(
        $"الرقم '{value}' مكرر في نفس الطلب.");

    public static Error UnitNotFound { get; } = Error.NotFound("الجهاز غير موجود.");

    public static Error SerialRequired { get; } = Error.Validation("رقم الجهاز مطلوب.");

    public static Error NotInStock { get; } = Error.Conflict(
        "الجهاز مش في المخزون، فمينفعش يتنقل.",
        ErrorCodes.UnitNotInStock);

    public static Error DuplicateSerial(string value) => Error.Conflict(
        $"الرقم '{value}' مسجّل قبل كده على جهاز موجود.",
        ErrorCodes.DuplicateSerial);
}
