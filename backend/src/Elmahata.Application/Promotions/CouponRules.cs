using System.Text;
using Elmahata.Domain.Common;
using Elmahata.Domain.Promotions;
using Elmahata.Domain.Sales;

namespace Elmahata.Application.Promotions;

internal static class CouponRules
{
    internal static string NormalizeCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return string.Empty;
        var result = new StringBuilder();
        foreach (char character in code.Trim().Normalize(NormalizationForm.FormKC))
        {
            char value = character switch
            {
                >= '\u0660' and <= '\u0669' => (char)('0' + character - '\u0660'),
                >= '\u06F0' and <= '\u06F9' => (char)('0' + character - '\u06F0'),
                _ => char.ToUpperInvariant(character),
            };
            result.Append(value);
        }
        return result.ToString();
    }

    internal static bool ValidTerms(CouponTermsInput? terms, DateTime now) =>
        terms is not null && terms.StartsAtUtc.Kind == DateTimeKind.Utc && terms.EndsAtUtc.Kind == DateTimeKind.Utc &&
        terms.StartsAtUtc < terms.EndsAtUtc && terms.EndsAtUtc > now && Enum.IsDefined(terms.Audience) &&
        Enum.IsDefined(terms.Mode) && PositiveMoney(terms.Value) && (terms.Mode != SaleDiscountMode.Percentage || terms.Value <= 100m) &&
        (terms.MaxDiscount is null || PositiveMoney(terms.MaxDiscount.Value)) && terms.MaxUsers is null or > 0;

    private static bool PositiveMoney(decimal amount) =>
        amount is > 0m and <= 9_999_999_999_999_999.99m && Money.Round2(amount) == amount;

    internal static IQueryable<CouponVersion> Effective(this IQueryable<CouponVersion> query, long id, DateTime now) =>
        query.Where(version => version.CouponId == id && version.PublishedAtUtc <= now && version.StartsAtUtc <= now &&
            now < version.EndsAtUtc && (version.SupersededAtUtc == null || now < version.SupersededAtUtc));

    // The start of the current uninterrupted published window. A new window cannot revive old restored rights.
    internal static DateTime ActiveSince(IEnumerable<CouponVersion> versions, DateTime now)
    {
        var start = now;
        foreach (var version in versions.Where(version => version.PublishedAtUtc.HasValue)
            .Select(version => (
                Start: version.StartsAtUtc > version.PublishedAtUtc!.Value ? version.StartsAtUtc : version.PublishedAtUtc.Value,
                End: version.SupersededAtUtc is DateTime end && end < version.EndsAtUtc ? end : version.EndsAtUtc))
            .Where(period => period.Start <= now && period.Start < period.End)
            .OrderByDescending(period => period.Start))
        {
            if (version.End >= start) start = version.Start;
        }
        return start;
    }
}
