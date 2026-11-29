namespace Elmahata.Application.Common;

/// <summary>
/// Messages of the validation attributes. Every attribute names one, so that the user reads
/// Arabic. A message without Arabic text is replaced with a general one.
/// </summary>
public static class ValidationMessages
{
    public const string Required = "هذا الحقل مطلوب.";
    public const string MaxLength = "الحد الأقصى {1} حرفاً.";
}
