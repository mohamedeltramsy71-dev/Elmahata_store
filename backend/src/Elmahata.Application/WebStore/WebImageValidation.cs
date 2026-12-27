using Elmahata.Application.Common;

namespace Elmahata.Application.WebStore;

internal static class WebImageValidation
{
    internal const int MaxBytes = 5 * 1024 * 1024;
    internal static string? Detect(ReadOnlySpan<byte> bytes) => ImageFileBoundary.Detect(bytes, MaxBytes);
}
