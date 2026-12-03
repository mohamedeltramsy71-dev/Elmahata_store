using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Printing;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Printing;

/// <summary>
/// Adding and changing print templates. A branch has one default template of each kind,
/// and the default is never deleted or stopped: another one takes its place first.
/// The kind and the branch of a template never change.
/// </summary>
public sealed class PrintProfileService
{
    private readonly IAppDbContext _context;
    private readonly IActivityLogger _activity;
    private readonly ICurrentUser _currentUser;
    private readonly PrintProfileReader _reader;

    public PrintProfileService(
        IAppDbContext context,
        IActivityLogger activity,
        ICurrentUser currentUser,
        PrintProfileReader reader)
    {
        _context = context;
        _activity = activity;
        _currentUser = currentUser;
        _reader = reader;
    }

    /// <summary>The first template of a kind in a branch becomes its default.</summary>
    public async Task<Result<PrintProfileDetails>> CreateAsync(
        CreatePrintProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The request cannot arrive without a value.
        var kind = request.Kind ?? throw new ArgumentException("The kind is missing.", nameof(request));
        var shapeError = CheckShape(kind, request, hasLogo: false);

        if (shapeError is not null)
        {
            return Result<PrintProfileDetails>.Failure(shapeError);
        }

        var resolved = await ResolveBranchAsync(request.BranchId, cancellationToken);

        if (resolved is not int branchId)
        {
            return Result<PrintProfileDetails>.Failure(PrintProfileErrors.BranchUnavailable);
        }

        var name = request.Name.Trim();

        if (await IsNameTakenAsync(branchId, kind, name, exceptProfileId: null, cancellationToken))
        {
            return Result<PrintProfileDetails>.Failure(PrintProfileErrors.NameTaken);
        }

        var hasDefault = await _context.PrintProfiles.AnyAsync(
            item => item.BranchId == branchId && item.Kind == kind && item.IsDefault,
            cancellationToken);
        var profile = new PrintProfile
        {
            BranchId = branchId,
            Kind = kind,
            Name = name,
            IsDefault = !hasDefault,
        };
        ApplySize(profile, request);

        if (kind == PrintKind.BarcodeLabel)
        {
            var label = new BarcodeLabelSettings();
            ApplyLabel(label, request.BarcodeLabel!);
            profile.BarcodeLabelSettings = label;
        }
        else
        {
            var receipt = new ReceiptSettings();
            ApplyReceipt(receipt, request.Receipt!);
            profile.ReceiptSettings = receipt;
        }

        // Two saves in one transaction, because the record needs the id of the new template.
        await using (var transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
        {
            _context.PrintProfiles.Add(profile);
            await _context.SaveChangesAsync(cancellationToken);
            Record(
                ActivityActions.PrintProfileCreated,
                profile,
                oldValues: null,
                newValues: PrintProfileMapping.ToDetails(profile));
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return Result<PrintProfileDetails>.Success(PrintProfileMapping.ToDetails(profile));
    }

    /// <summary>Replaces every detail and setting, but not the logo.</summary>
    public async Task<Result<PrintProfileDetails>> UpdateAsync(
        int id,
        UpdatePrintProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var loaded = await LoadAsync(id, cancellationToken);

        if (loaded is null)
        {
            return Result<PrintProfileDetails>.Failure(PrintProfileErrors.NotFound);
        }

        var profile = loaded.Profile;
        var shapeError = CheckShape(profile.Kind, request, hasLogo: loaded.Receipt?.LogoImage is not null);

        if (shapeError is not null)
        {
            return Result<PrintProfileDetails>.Failure(shapeError);
        }

        var name = request.Name.Trim();

        if (await IsNameTakenAsync(profile.BranchId, profile.Kind, name, id, cancellationToken))
        {
            return Result<PrintProfileDetails>.Failure(PrintProfileErrors.NameTaken);
        }

        // The request cannot arrive without a value.
        var isActive = request.IsActive ?? profile.IsActive;

        if (profile.IsDefault && !isActive)
        {
            return Result<PrintProfileDetails>.Failure(PrintProfileErrors.IsDefault);
        }

        var before = PrintProfileMapping.ToDetails(profile);

        profile.Name = name;
        profile.IsActive = isActive;
        ApplySize(profile, request);

        if (profile.Kind == PrintKind.BarcodeLabel)
        {
            var label = loaded.Label ?? new BarcodeLabelSettings();
            ApplyLabel(label, request.BarcodeLabel!);
            profile.BarcodeLabelSettings = label;
        }
        else
        {
            var receipt = loaded.Receipt ?? new ReceiptSettings();
            ApplyReceipt(receipt, request.Receipt!);
            profile.ReceiptSettings = receipt;
        }

        var after = PrintProfileMapping.ToDetails(profile);

        if (after != before)
        {
            Record(ActivityActions.PrintProfileUpdated, profile, before, after);
            await _context.SaveChangesAsync(cancellationToken);
        }

        return Result<PrintProfileDetails>.Success(after);
    }

    /// <summary>Deletes a template with its settings. The default one is kept.</summary>
    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var loaded = await LoadAsync(id, cancellationToken);

        if (loaded is null)
        {
            return Result.Failure(PrintProfileErrors.NotFound);
        }

        if (loaded.Profile.IsDefault)
        {
            return Result.Failure(PrintProfileErrors.IsDefault);
        }

        if (await _context.TerminalPrinters.AnyAsync(printer => printer.PrintProfileId == id, cancellationToken))
        {
            return Result.Failure(PrintProfileErrors.InUse);
        }

        Record(
            ActivityActions.PrintProfileDeleted,
            loaded.Profile,
            oldValues: PrintProfileMapping.ToDetails(loaded.Profile),
            newValues: null);
        _context.PrintProfiles.Remove(loaded.Profile);
        await _context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    /// <summary>Makes the template the default of its kind in its branch.</summary>
    public async Task<Result<PrintProfileDetails>> SetDefaultAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var loaded = await LoadAsync(id, cancellationToken);

        if (loaded is null)
        {
            return Result<PrintProfileDetails>.Failure(PrintProfileErrors.NotFound);
        }

        var profile = loaded.Profile;

        if (!profile.IsActive)
        {
            return Result<PrintProfileDetails>.Failure(PrintProfileErrors.Inactive);
        }

        if (profile.IsDefault)
        {
            return Result<PrintProfileDetails>.Success(PrintProfileMapping.ToDetails(profile));
        }

        var branchId = profile.BranchId;
        var kind = profile.Kind;
        var previous = await _context.PrintProfiles.SingleOrDefaultAsync(
            item => item.BranchId == branchId && item.Kind == kind && item.IsDefault,
            cancellationToken);

        // Two saves in one transaction: the database allows one default at a time,
        // so the old one is released before the new one is taken.
        await using (var transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
        {
            if (previous is not null)
            {
                previous.IsDefault = false;
                await _context.SaveChangesAsync(cancellationToken);
            }

            profile.IsDefault = true;
            Record(
                ActivityActions.PrintProfileDefaultChanged,
                profile,
                oldValues: new { DefaultProfileId = previous?.Id },
                newValues: new { DefaultProfileId = profile.Id });
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return Result<PrintProfileDetails>.Success(PrintProfileMapping.ToDetails(profile));
    }

    /// <summary>Stores the logo of a receipt template, replacing the one it has.</summary>
    public async Task<Result<PrintProfileDetails>> SetLogoAsync(
        int id,
        byte[] content,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        var loaded = await LoadAsync(id, cancellationToken);

        if (loaded is null)
        {
            return Result<PrintProfileDetails>.Failure(PrintProfileErrors.NotFound);
        }

        if (loaded.Profile.Kind != PrintKind.Receipt || loaded.Receipt is null)
        {
            return Result<PrintProfileDetails>.Failure(PrintProfileErrors.NotReceipt);
        }

        if (content.Length == 0)
        {
            return Result<PrintProfileDetails>.Failure(PrintProfileErrors.LogoMissing);
        }

        if (content.Length > PrintLogoFile.MaxBytes)
        {
            return Result<PrintProfileDetails>.Failure(PrintProfileErrors.LogoTooLarge);
        }

        var contentType = PrintLogoFile.ContentTypeOf(content);

        if (contentType is null)
        {
            return Result<PrintProfileDetails>.Failure(PrintProfileErrors.LogoNotImage);
        }

        loaded.Receipt.LogoImage = content;

        // The picture itself is never recorded, only what it is.
        Record(
            ActivityActions.PrintProfileLogoChanged,
            loaded.Profile,
            oldValues: null,
            newValues: new { HasLogo = true, ContentType = contentType, SizeBytes = content.Length });
        await _context.SaveChangesAsync(cancellationToken);

        return Result<PrintProfileDetails>.Success(PrintProfileMapping.ToDetails(loaded.Profile));
    }

    /// <summary>Removes the logo, which also stops the receipt from showing it.</summary>
    public async Task<Result<PrintProfileDetails>> RemoveLogoAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var loaded = await LoadAsync(id, cancellationToken);

        if (loaded is null)
        {
            return Result<PrintProfileDetails>.Failure(PrintProfileErrors.NotFound);
        }

        if (loaded.Receipt?.LogoImage is not null)
        {
            loaded.Receipt.LogoImage = null;
            loaded.Receipt.ShowLogo = false;
            Record(
                ActivityActions.PrintProfileLogoRemoved,
                loaded.Profile,
                oldValues: null,
                newValues: new { HasLogo = false });
            await _context.SaveChangesAsync(cancellationToken);
        }

        return Result<PrintProfileDetails>.Success(PrintProfileMapping.ToDetails(loaded.Profile));
    }

    // A label needs label settings and a receipt needs receipt settings, never both.
    private static Error? CheckShape(PrintKind kind, PrintProfileRequest request, bool hasLogo)
    {
        if (kind == PrintKind.BarcodeLabel)
        {
            if (request.Receipt is not null)
            {
                return PrintProfileErrors.ReceiptSettingsOnLabel;
            }

            if (request.BarcodeLabel is null)
            {
                return PrintProfileErrors.MissingLabelSettings;
            }

            return request.HeightMm is null ? PrintProfileErrors.LabelHeightMissing : null;
        }

        if (request.BarcodeLabel is not null)
        {
            return PrintProfileErrors.LabelSettingsOnReceipt;
        }

        if (request.Receipt is null)
        {
            return PrintProfileErrors.MissingReceiptSettings;
        }

        return request.Receipt.ShowLogo && !hasLogo ? PrintProfileErrors.LogoRequired : null;
    }

    private static void ApplySize(PrintProfile profile, PrintProfileRequest request)
    {
        // The request cannot arrive without a width.
        profile.WidthMm = request.WidthMm
            ?? throw new ArgumentException("The width is missing.", nameof(request));
        profile.HeightMm = request.HeightMm;
    }

    private static void ApplyLabel(BarcodeLabelSettings settings, BarcodeLabelSettingsRequest request)
    {
        settings.MarginTopMm = request.MarginTopMm;
        settings.MarginLeftMm = request.MarginLeftMm;
        settings.BarcodeHeightMm = request.BarcodeHeightMm;

        // The request cannot arrive without these.
        settings.Symbology = request.Symbology
            ?? throw new ArgumentException("The symbology is missing.", nameof(request));
        settings.CodeSource = request.CodeSource
            ?? throw new ArgumentException("The code source is missing.", nameof(request));
        settings.ShowItemName = request.ShowItemName;
        settings.ShowItemCode = request.ShowItemCode;
        settings.ShowPrice = request.ShowPrice;
        settings.ShowStoreName = request.ShowStoreName;
        settings.StoreNameText = request.StoreNameText;
        settings.FontName = request.FontName.Trim();
        settings.TitleFontSize = request.TitleFontSize;
        settings.ItemNameFontSize = request.ItemNameFontSize;
        settings.CodeFontSize = request.CodeFontSize;
        settings.PriceFontSize = request.PriceFontSize;
        settings.LabelsPerRow = request.LabelsPerRow;
        settings.DoubleVertical = request.DoubleVertical;
        settings.GapBetweenLabelsMm = request.GapBetweenLabelsMm;
        settings.PriceIncludesTax = request.PriceIncludesTax;
        settings.ItemNameTwoLines = request.ItemNameTwoLines;
    }

    // The logo is not touched here.
    private static void ApplyReceipt(ReceiptSettings settings, ReceiptSettingsRequest request)
    {
        settings.ShowLogo = request.ShowLogo;
        settings.ShowStoreName = request.ShowStoreName;
        settings.ShowBranchAddress = request.ShowBranchAddress;
        settings.ShowPhone = request.ShowPhone;
        settings.ShowCashierName = request.ShowCashierName;
        settings.ShowCustomerName = request.ShowCustomerName;
        settings.ShowWarrantyTerms = request.ShowWarrantyTerms;
        settings.FooterNote = request.FooterNote;
        settings.FontSize = request.FontSize;
        settings.Copies = request.Copies;
    }

    // The settings are read together with the template, and are followed when it changes.
    private async Task<LoadedProfile?> LoadAsync(int id, CancellationToken cancellationToken) =>
        await _context.PrintProfiles
            .Where(item => item.Id == id)
            .Select(item => new LoadedProfile(
                item,
                item.BarcodeLabelSettings,
                item.ReceiptSettings))
            .SingleOrDefaultAsync(cancellationToken);

    // Returns null when the branch does not exist, or is not one the user works in.
    private async Task<int?> ResolveBranchAsync(int? requested, CancellationToken cancellationToken)
    {
        var worksInAnyBranch = _currentUser.HasAllBranchAccess;

        if (requested is not int branchId)
        {
            if (!worksInAnyBranch && _currentUser.BranchId is int own)
            {
                return own;
            }

            return await _context.Branches
                .Where(branch => branch.IsMain)
                .Select(branch => branch.Id)
                .SingleAsync(cancellationToken);
        }

        if (!worksInAnyBranch && branchId != _currentUser.BranchId)
        {
            return null;
        }

        var exists = await _context.Branches.AnyAsync(branch => branch.Id == branchId, cancellationToken);

        return exists ? branchId : null;
    }

    // The database ignores the letter case.
    private Task<bool> IsNameTakenAsync(
        int branchId,
        PrintKind kind,
        string name,
        int? exceptProfileId,
        CancellationToken cancellationToken) =>
        _context.PrintProfiles.AnyAsync(
            item => item.BranchId == branchId
                && item.Kind == kind
                && item.Name == name
                && item.Id != exceptProfileId,
            cancellationToken);

    // The record belongs to the branch of the template.
    private void Record(string action, PrintProfile profile, object? oldValues, object? newValues) =>
        _activity.Add(new ActivityEntry(
            action,
            ActivityEntityTypes.PrintProfile,
            profile.Id.ToString(CultureInfo.InvariantCulture))
        {
            OldValues = oldValues,
            NewValues = newValues,
            Actor = new ActivityActor(_currentUser.UserId, profile.BranchId),
        });

    private sealed record LoadedProfile(
        PrintProfile Profile,
        BarcodeLabelSettings? Label,
        ReceiptSettings? Receipt);
}
