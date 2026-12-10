using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Settings;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Catalog;

/// <summary>One label: what is printed on it.</summary>
public sealed record LabelLine(string DisplayName, string Code, string CodeType, decimal Price);

/// <summary>The data of the labels of one variant. The label itself is drawn by the client.</summary>
public sealed record VariantLabelData(
    int VariantId,
    string StoreName,
    string Currency,
    int Copies,
    IReadOnlyList<LabelLine> Labels);

/// <summary>Reads what a barcode label shows. It prints the sale price, never the cost.</summary>
public sealed class VariantLabelReader
{
    private const int MaxCopies = 500;

    private readonly IAppDbContext _context;
    private readonly SettingsReader _settings;

    public VariantLabelReader(IAppDbContext context, SettingsReader settings)
    {
        _context = context;
        _settings = settings;
    }

    public async Task<Result<VariantLabelData>> GetAsync(
        int variantId,
        int copies,
        CancellationToken cancellationToken = default)
    {
        if (copies is < 1 or > MaxCopies)
        {
            return Result<VariantLabelData>.Failure(Error.Validation(
                $"عدد النسخ من 1 لحد {MaxCopies}.",
                ErrorCodes.ValidationFailed));
        }

        // An inactive variant still prints: the label is for a piece that is on the shelf.
        var variant = await _context.ProductVariants
            .AsNoTracking()
            .Where(item => item.Id == variantId)
            .Select(item => new { item.DisplayName, item.SalePrice })
            .SingleOrDefaultAsync(cancellationToken);

        if (variant is null)
        {
            return Result<VariantLabelData>.Failure(Error.NotFound("المتغير غير موجود."));
        }

        // The primary code if it is on, otherwise the oldest code that is on.
        var code = await _context.ProductCodes
            .AsNoTracking()
            .Where(item => item.VariantId == variantId && item.IsActive)
            .OrderByDescending(item => item.IsPrimary)
            .ThenBy(item => item.Id)
            .Select(item => new { item.Code, item.CodeType })
            .FirstOrDefaultAsync(cancellationToken);

        if (code is null)
        {
            return Result<VariantLabelData>.Failure(Error.Conflict(
                "المتغير ده مالوش كود شغال يتطبع على الملصق.",
                ErrorCodes.VariantHasNoCode));
        }

        var settings = await _settings.GetAsync(null, cancellationToken);

        if (settings.IsFailure)
        {
            return Result<VariantLabelData>.Failure(settings.Error);
        }

        var line = new LabelLine(variant.DisplayName, code.Code, code.CodeType.ToString(), variant.SalePrice);

        return Result<VariantLabelData>.Success(new VariantLabelData(
            variantId,
            settings.Value.StoreName,
            settings.Value.Currency,
            copies,
            Enumerable.Repeat(line, copies).ToList()));
    }
}
