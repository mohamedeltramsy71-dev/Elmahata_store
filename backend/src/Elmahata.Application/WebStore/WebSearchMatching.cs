using Elmahata.Domain.Catalog;

namespace Elmahata.Application.WebStore;

/// <summary>Culture-independent storefront matching on the catalog's normalized Arabic text.</summary>
internal static class WebSearchMatching
{
    public static int? Score(string normalized, string title, string product, string category, bool fuzzy)
    {
        var names = new[] { SearchNormalizer.Normalize(title), SearchNormalizer.Normalize(product), SearchNormalizer.Normalize(category) };
        if (normalized.Length == 0)
        {
            return 0;
        }

        var words = names.SelectMany(value => value.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToArray();
        var parts = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (names[0] == normalized) return 0;
        if (names[0].StartsWith(normalized, StringComparison.Ordinal)) return 1;
        if (parts.All(part => words.Any(word => word.StartsWith(part, StringComparison.Ordinal)))) return 2;
        if (parts.All(part => words.Any(word => word.Contains(part, StringComparison.Ordinal)))) return 3;
        if (!fuzzy || words.Length == 0)
        {
            return null;
        }

        var total = 0;
        foreach (var part in parts)
        {
            if (words.Any(word => word.StartsWith(part, StringComparison.Ordinal))) continue;
            var limit = part.Length < 4 ? 0 : part.Length < 8 ? 1 : 2;
            var distance = words.Where(word => Math.Abs(part.Length - word.Length) <= limit)
                .Select(word => Distance(part, word)).DefaultIfEmpty(int.MaxValue).Min();
            if (distance > limit) return null;
            total += distance;
        }

        return 10 + total;
    }

    private static int Distance(string left, string right)
    {
        var costs = new int[left.Length + 1, right.Length + 1];
        for (var i = 0; i <= left.Length; i++) costs[i, 0] = i;
        for (var j = 0; j <= right.Length; j++) costs[0, j] = j;
        for (var i = 1; i <= left.Length; i++)
        {
            for (var j = 1; j <= right.Length; j++)
            {
                var replace = costs[i - 1, j - 1] + (left[i - 1] == right[j - 1] ? 0 : 1);
                var edit = Math.Min(replace, Math.Min(costs[i - 1, j], costs[i, j - 1]) + 1);
                if (i > 1 && j > 1 && left[i - 1] == right[j - 2] && left[i - 2] == right[j - 1])
                {
                    edit = Math.Min(edit, costs[i - 2, j - 2] + 1);
                }

                costs[i, j] = edit;
            }
        }

        return costs[left.Length, right.Length];
    }
}
