using System.Globalization;

namespace Elmahata.Application.Numbering;

/// <summary>
/// How a number is written: the prefix, the year if the numbering restarts every year, then
/// the number with at least six digits. A sequence that never restarts has year zero.
/// </summary>
public static class DocumentNumberFormat
{
    public static string Format(string? prefix, short year, long number)
    {
        var head = year == DefaultDocumentSequences.ContinuousYear
            ? prefix
            : string.Concat(prefix, year.ToString(CultureInfo.InvariantCulture));
        var digits = number.ToString("000000", CultureInfo.InvariantCulture);

        return string.IsNullOrEmpty(head) ? digits : $"{head}-{digits}";
    }
}
