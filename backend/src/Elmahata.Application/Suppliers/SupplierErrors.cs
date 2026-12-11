using Elmahata.Application.Common;

namespace Elmahata.Application.Suppliers;

public static class SupplierErrors
{
    public static readonly Error NotFound =
        Error.NotFound("المورد غير موجود.", ErrorCodes.NotFound);

    public static readonly Error NameTaken =
        Error.Conflict("يوجد مورد شركة بهذا الاسم بالفعل.", ErrorCodes.SupplierNameTaken);

    public static readonly Error PhoneRequired =
        Error.Validation("رقم الهاتف مطلوب للفرد البائع.", ErrorCodes.SupplierPhoneRequired);

    public static readonly Error PhoneTaken =
        Error.Conflict("يوجد فرد بائع مسجل برقم الهاتف هذا بالفعل.", ErrorCodes.SupplierPhoneTaken);

    public static readonly Error NationalIdRequired =
        Error.Validation("الرقم القومي مطلوب للفرد البائع.", ErrorCodes.SupplierNationalIdRequired);

    public static readonly Error NationalIdInvalid =
        Error.Validation("الرقم القومي غير صحيح. يجب أن يكون 14 رقماً مصرياً صحيحاً.", ErrorCodes.SupplierNationalIdInvalid);

    public static readonly Error NationalIdTaken =
        Error.Conflict("يوجد فرد بائع مسجل بهذا الرقم القومي بالفعل.", ErrorCodes.SupplierNationalIdTaken);

    public static readonly Error NotIndividual =
        Error.Conflict("بيانات البطاقة متاحة للأفراد البائعين فقط.", ErrorCodes.SupplierNotIndividual);

    public static readonly Error IdentityImageNotFound =
        Error.NotFound("صورة البطاقة غير موجودة.", ErrorCodes.NotFound);

    public static readonly Error IdentityImageInvalid =
        Error.Validation("صورة البطاقة يجب أن تكون بصيغة PNG أو JPEG أو WebP.", ErrorCodes.SupplierIdentityImageInvalid);

    public static readonly Error IdentityImageTooLarge =
        Error.Validation("حجم صورة البطاقة يتجاوز الحد الأقصى المسموح به (2 ميجابايت).", ErrorCodes.SupplierIdentityImageTooLarge);

    public static readonly Error InUse =
        Error.Conflict("لا يمكن حذف المورد لوجود معاملات أو رصيد مرتبط به.", ErrorCodes.SupplierInUse);
}