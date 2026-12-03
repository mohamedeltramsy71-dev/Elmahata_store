using System.Globalization;
using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Settings;

/// <summary>
/// Changing the settings. Every value is normalized before it is saved, and nothing is saved
/// unless every value in the request is valid.
/// </summary>
public sealed class SettingsService
{
    private readonly IAppDbContext _context;
    private readonly IActivityLogger _activity;
    private readonly ICurrentUser _currentUser;
    private readonly SettingsReader _reader;

    public SettingsService(
        IAppDbContext context,
        IActivityLogger activity,
        ICurrentUser currentUser,
        SettingsReader reader)
    {
        _context = context;
        _activity = activity;
        _currentUser = currentUser;
        _reader = reader;
    }

    public async Task<Result<SettingsDetails>> UpdateAsync(
        int? requestedBranchId,
        UpdateSettingsRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var resolved = await _reader.ResolveScopeAsync(requestedBranchId, cancellationToken);

        if (resolved.IsFailure)
        {
            return Result<SettingsDetails>.Failure(resolved.Error);
        }

        var branchId = resolved.Value.BranchId;

        // The request cannot arrive without values.
        var values = request.Values ?? throw new ArgumentException("The values are missing.", nameof(request));
        var parsed = Parse(values, general: branchId is null);

        if (parsed.Errors.Count > 0)
        {
            return Result<SettingsDetails>.Failure(SettingsErrors.Invalid(parsed.Errors));
        }

        var rows = await _context.AppSettings
            .Where(setting => setting.BranchId == branchId)
            .ToListAsync(cancellationToken);
        var before = new Dictionary<string, string?>();
        var after = new Dictionary<string, string?>();

        foreach (var (key, change) in parsed.Changes)
        {
            var value = change.Value;
            var row = rows.Find(item => item.Key == key);
            var field = SettingKeys.ToField(key);

            if (change.Remove)
            {
                if (row is not null)
                {
                    before[field] = row.Value;
                    after[field] = null;
                    _context.AppSettings.Remove(row);
                }
            }
            else if (row is null)
            {
                after[field] = value;
                _context.AppSettings.Add(new AppSetting { BranchId = branchId, Key = key, Value = value });
            }
            else if (row.Value != value)
            {
                before[field] = row.Value;
                after[field] = value;
                row.Value = value;
            }
        }

        if (after.Count > 0)
        {
            _activity.Add(new ActivityEntry(
                ActivityActions.SettingsUpdated,
                ActivityEntityTypes.Settings,
                branchId is int id ? id.ToString(CultureInfo.InvariantCulture) : "general")
            {
                OldValues = before,
                NewValues = after,
                Actor = new ActivityActor(_currentUser.UserId, branchId),
            });
            await _context.SaveChangesAsync(cancellationToken);
        }

        return Result<SettingsDetails>.Success(await _reader.ReadAsync(branchId, cancellationToken));
    }

    // Checks every value, so that one answer lists every mistake. A null value is only for a branch.
    private static ParsedValues Parse(Dictionary<string, JsonElement> values, bool general)
    {
        var changes = new Dictionary<string, SettingChange>();
        var errors = new Dictionary<string, string[]>();

        if (values.Count == 0)
        {
            errors["values"] = ["اكتب إعداداً واحداً على الأقل."];
        }

        foreach (var (name, element) in values)
        {
            var field = $"values.{name}";
            var key = SettingKeys.Find(name);

            if (key is null)
            {
                errors[field] = ["هذا الإعداد غير موجود."];
                continue;
            }

            if (changes.ContainsKey(key))
            {
                errors[field] = ["هذا الإعداد مكتوب أكثر من مرة."];
                continue;
            }

            var raw = Text(element, out var supported);

            if (!supported)
            {
                errors[field] = ["القيمة غير صحيحة."];
            }
            else if (raw is null)
            {
                if (general)
                {
                    errors[field] = ["لا يمكن مسح الإعداد العام."];
                }
                else
                {
                    changes[key] = new SettingChange(null, Remove: true);
                }
            }
            else if (SettingNormalizer.TryNormalize(key, raw, out var normalized, out var error))
            {
                changes[key] = new SettingChange(normalized, Remove: false);
            }
            else
            {
                errors[field] = [error];
            }
        }

        return new ParsedValues(changes, errors);
    }

    // Words, numbers and yes or no are accepted. A list or an object is not.
    private static string? Text(JsonElement element, out bool supported)
    {
        supported = true;

        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                return element.GetString();
            case JsonValueKind.Number:
                return element.GetRawText();
            case JsonValueKind.True:
                return "true";
            case JsonValueKind.False:
                return "false";
            case JsonValueKind.Null:
                return null;
            default:
                supported = false;
                return null;
        }
    }

    // Remove is for a branch that gives up its own value. An empty phone number is a value, not a removal.
    private sealed record SettingChange(string? Value, bool Remove);

    private sealed record ParsedValues(
        Dictionary<string, SettingChange> Changes,
        Dictionary<string, string[]> Errors);
}
