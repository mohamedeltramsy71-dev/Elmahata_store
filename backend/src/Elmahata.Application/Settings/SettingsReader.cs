using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Settings;

/// <summary>
/// Reads the settings. The owner reads the general ones, or those of any branch. Staff
/// of a branch only read the settings of their own branch.
/// </summary>
public sealed class SettingsReader
{
    private readonly IAppDbContext _context;
    private readonly ICurrentUser _currentUser;

    public SettingsReader(IAppDbContext context, ICurrentUser currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public async Task<Result<SettingsDetails>> GetAsync(
        int? requestedBranchId,
        CancellationToken cancellationToken = default)
    {
        var resolved = await ResolveScopeAsync(requestedBranchId, cancellationToken);

        return resolved.IsFailure
            ? Result<SettingsDetails>.Failure(resolved.Error)
            : Result<SettingsDetails>.Success(await ReadAsync(resolved.Value.BranchId, cancellationToken));
    }

    /// <summary>
    /// Whose settings a request is about. The owner who names no branch means the general
    /// settings, and staff who name none mean their own branch.
    /// </summary>
    internal async Task<Result<SettingsScope>> ResolveScopeAsync(
        int? requested,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.HasAllBranchAccess)
        {
            var own = _currentUser.BranchId;

            return own is not null && (requested is null || requested == own)
                ? Result<SettingsScope>.Success(new SettingsScope(own))
                : Result<SettingsScope>.Failure(SettingsErrors.BranchUnavailable);
        }

        if (requested is not int branchId)
        {
            return Result<SettingsScope>.Success(new SettingsScope(null));
        }

        var exists = await _context.Branches.AnyAsync(branch => branch.Id == branchId, cancellationToken);

        return exists
            ? Result<SettingsScope>.Success(new SettingsScope(branchId))
            : Result<SettingsScope>.Failure(SettingsErrors.BranchUnavailable);
    }

    internal async Task<SettingsDetails> ReadAsync(int? branchId, CancellationToken cancellationToken)
    {
        var rows = await _context.AppSettings
            .AsNoTracking()
            .Where(setting => setting.BranchId == null || setting.BranchId == branchId)
            .Select(setting => new { setting.BranchId, setting.Key, setting.Value })
            .ToListAsync(cancellationToken);
        var general = rows.Where(row => row.BranchId == null).ToDictionary(row => row.Key, row => row.Value);
        var own = rows.Where(row => branchId != null && row.BranchId == branchId)
            .ToDictionary(row => row.Key, row => row.Value);

        // The branch's own value wins, even when it is empty. Then the general value, then the default.
        string? Value(string key) =>
            own.TryGetValue(key, out var mine) ? mine
            : general.TryGetValue(key, out var shared) ? shared
            : DefaultSettings.General.GetValueOrDefault(key);

        return new SettingsDetails(
            branchId,
            Value(SettingKeys.StoreName) ?? DefaultSettings.StoreName,
            Value(SettingKeys.StorePhone),
            Value(SettingKeys.Currency) ?? DefaultSettings.General[SettingKeys.Currency],
            bool.TryParse(Value(SettingKeys.TaxEnabled), out var enabled) && enabled,
            decimal.TryParse(Value(SettingKeys.TaxRate), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var rate)
                ? rate
                : 0m,
            byte.TryParse(Value(SettingKeys.BusinessDayStartHour), NumberStyles.None, CultureInfo.InvariantCulture, out var hour)
                ? hour
                : (byte)0,
            SettingKeys.All.Where(own.ContainsKey).Select(SettingKeys.ToField).ToList());
    }
}

/// <summary>Null is the general settings.</summary>
internal sealed record SettingsScope(int? BranchId);
