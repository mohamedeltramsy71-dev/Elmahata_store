namespace Elmahata.Application.Numbering;

/// <summary>A number given to a document: the number itself, and the text printed on it.</summary>
public sealed record DocumentNumber(long Number, string Text);
