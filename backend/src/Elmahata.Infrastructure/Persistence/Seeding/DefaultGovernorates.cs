using Elmahata.Domain.Shipping;

namespace Elmahata.Infrastructure.Persistence.Seeding;

internal static class DefaultGovernorates
{
    private static readonly (string Code, string Name)[] Values =
    [
        ("CAIRO", "القاهرة"),
        ("GIZA", "الجيزة"),
        ("ALEXANDRIA", "الإسكندرية"),
        ("DAKAHLIA", "الدقهلية"),
        ("RED_SEA", "البحر الأحمر"),
        ("BEHEIRA", "البحيرة"),
        ("FAYOUM", "الفيوم"),
        ("GHARBIA", "الغربية"),
        ("ISMAILIA", "الإسماعيلية"),
        ("MENOUFIA", "المنوفية"),
        ("MINYA", "المنيا"),
        ("QALYUBIA", "القليوبية"),
        ("NEW_VALLEY", "الوادي الجديد"),
        ("SUEZ", "السويس"),
        ("ASWAN", "أسوان"),
        ("ASSIUT", "أسيوط"),
        ("BENI_SUEF", "بني سويف"),
        ("PORT_SAID", "بورسعيد"),
        ("DAMIETTA", "دمياط"),
        ("SHARQIA", "الشرقية"),
        ("SOUTH_SINAI", "جنوب سيناء"),
        ("KAFR_EL_SHEIKH", "كفر الشيخ"),
        ("MATROUH", "مطروح"),
        ("LUXOR", "الأقصر"),
        ("QENA", "قنا"),
        ("NORTH_SINAI", "شمال سيناء"),
        ("SOHAG", "سوهاج"),
    ];

    internal static IEnumerable<Governorate> Missing(IEnumerable<string> existingCodes)
    {
        var existing = existingCodes.ToHashSet(StringComparer.OrdinalIgnoreCase);

        return Values
            .Where(item => !existing.Contains(item.Code))
            .Select(item => new Governorate { Code = item.Code, NameAr = item.Name });
    }
}
