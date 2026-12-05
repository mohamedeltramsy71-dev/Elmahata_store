using System.Globalization;

namespace Elmahata.Domain.Catalog;

/// <summary>
/// The fingerprint of a variant's values, such as "1=5;2=9". The same values give the same
/// key in any order, so a product cannot have the same combination twice.
/// </summary>
public static class AttributesKey
{
    /// <summary>No values give an empty key, which is the default variant.</summary>
    public static string Build(IEnumerable<(int AttributeId, int ValueId)> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        var ordered = values.OrderBy(value => value.AttributeId).ToList();

        if (ordered.Select(value => value.AttributeId).Distinct().Count() != ordered.Count)
        {
            throw new ArgumentException("A variant has one value for each attribute.", nameof(values));
        }

        return string.Join(
            ';',
            ordered.Select(value => string.Create(
                CultureInfo.InvariantCulture,
                $"{value.AttributeId}={value.ValueId}")));
    }
}
