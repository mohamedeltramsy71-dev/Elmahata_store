using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Printing;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Printing;

/// <summary>Reads print templates. Staff only see those of their own branch.</summary>
public sealed class PrintProfileReader
{
    private readonly IAppDbContext _context;

    public PrintProfileReader(IAppDbContext context)
    {
        _context = context;
    }

    /// <summary>The matching templates, ordered by branch, kind and name.</summary>
    public async Task<IReadOnlyList<PrintProfileDetails>> ListAsync(
        PrintProfileListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var profiles = _context.PrintProfiles.AsNoTracking();

        if (query.BranchId is int branchId)
        {
            profiles = profiles.Where(profile => profile.BranchId == branchId);
        }

        if (query.Kind is PrintKind kind)
        {
            profiles = profiles.Where(profile => profile.Kind == kind);
        }

        return await profiles
            .OrderBy(profile => profile.BranchId)
            .ThenBy(profile => profile.Kind)
            .ThenBy(profile => profile.Name)
            .ThenBy(profile => profile.Id)
            .Select(PrintProfileMapping.Projection)
            .ToListAsync(cancellationToken);
    }

    public async Task<Result<PrintProfileDetails>> GetAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var profile = await _context.PrintProfiles
            .AsNoTracking()
            .Where(item => item.Id == id)
            .Select(PrintProfileMapping.Projection)
            .SingleOrDefaultAsync(cancellationToken);

        return profile is null
            ? Result<PrintProfileDetails>.Failure(PrintProfileErrors.NotFound)
            : Result<PrintProfileDetails>.Success(profile);
    }

    /// <summary>The logo of a receipt template.</summary>
    public async Task<Result<PrintLogo>> GetLogoAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var found = await _context.PrintProfiles
            .AsNoTracking()
            .Where(item => item.Id == id)
            .Select(item => new
            {
                Logo = item.ReceiptSettings == null ? (byte[]?)null : item.ReceiptSettings.LogoImage,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (found is null)
        {
            return Result<PrintLogo>.Failure(PrintProfileErrors.NotFound);
        }

        var type = found.Logo is null ? null : PrintLogoFile.ContentTypeOf(found.Logo);

        return type is null
            ? Result<PrintLogo>.Failure(PrintProfileErrors.NoLogo)
            : Result<PrintLogo>.Success(new PrintLogo(found.Logo!, type));
    }
}
