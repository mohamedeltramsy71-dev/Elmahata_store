using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Customers;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class WebAddressRequest
{
    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(80, ErrorMessage = ValidationMessages.MaxLength)]
    public string Label { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(200, ErrorMessage = ValidationMessages.MaxLength)]
    public string RecipientName { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(40, ErrorMessage = ValidationMessages.MaxLength)]
    public string Phone { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(40, ErrorMessage = ValidationMessages.MaxLength)]
    public string WhatsApp { get; init; } = string.Empty;

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int GovernorateId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string City { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(400, ErrorMessage = ValidationMessages.MaxLength)]
    public string Address { get; init; } = string.Empty;

    [MaxLength(20, ErrorMessage = ValidationMessages.MaxLength)]
    public string? PostalCode { get; init; }

    public bool IsDefault { get; init; }

    public byte[]? RowVersion { get; init; }
}

public sealed record WebAddressDetails(long Id, string Label, string RecipientName, string Phone, string WhatsApp,
    int GovernorateId, string City, string Address, string? PostalCode, bool IsDefault, byte[] RowVersion);

public sealed class CustomerAddresses(IAppDbContext db, IClock clock)
{
    public async Task<IReadOnlyList<WebAddressDetails>> ListAsync(int accountId, CancellationToken token) =>
        await Active(accountId).AsNoTracking().OrderByDescending(row => row.IsDefault).ThenBy(row => row.Id)
            .Select(row => new WebAddressDetails(row.Id, row.Label, row.RecipientName, row.Phone, row.WhatsApp,
                row.GovernorateId, row.City, row.Address, row.PostalCode, row.IsDefault, row.RowVersion)).ToListAsync(token);

    public async Task<Result<WebAddressDetails>> SaveAsync(int accountId, long? id, WebAddressRequest request, CancellationToken token)
    {
        if (!EgyptianPhone.TryNormalize(request.Phone, out var phone) ||
            !EgyptianPhone.TryNormalize(request.WhatsApp, out var whatsapp) ||
            !await db.Governorates.AnyAsync(row => row.Id == request.GovernorateId && row.IsActive, token))
        {
            return Result<WebAddressDetails>.Failure(Error.Validation("الهاتف أو واتساب أو المحافظة غير صالحة."));
        }

        await using var transaction = await db.BeginConsistentReadAsync(token);
        var owned = Active(accountId);
        var address = id is long addressId ? await owned.SingleOrDefaultAsync(row => row.Id == addressId, token)
            : new WebAddress { AccountId = accountId };
        if (address is null)
        {
            return Result<WebAddressDetails>.Failure(NotFound());
        }

        if (id is not null && (request.RowVersion is null || !address.RowVersion.SequenceEqual(request.RowVersion)))
        {
            return Result<WebAddressDetails>.Failure(Error.Conflict("العنوان تغير. اقرأ العنوان من جديد.", "web_address_stale"));
        }

        if (request.IsDefault)
        {
            var previous = await owned.SingleOrDefaultAsync(row => row.IsDefault && row.Id != address.Id, token);
            if (previous is not null)
            {
                previous.IsDefault = false;
                await db.SaveChangesAsync(token);
            }
        }

        address.Label = request.Label.Trim();
        address.RecipientName = request.RecipientName.Trim();
        address.Phone = phone;
        address.WhatsApp = whatsapp;
        address.GovernorateId = request.GovernorateId;
        address.City = request.City.Trim();
        address.Address = request.Address.Trim();
        address.PostalCode = string.IsNullOrWhiteSpace(request.PostalCode) ? null : request.PostalCode.Trim();
        address.IsDefault = request.IsDefault;
        if (id is null)
        {
            db.WebAddresses.Add(address);
        }

        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return Result<WebAddressDetails>.Success(new(address.Id, address.Label, address.RecipientName,
            address.Phone, address.WhatsApp, address.GovernorateId, address.City, address.Address,
            address.PostalCode, address.IsDefault, address.RowVersion));
    }

    public async Task<Result> DisableAsync(int accountId, long id, CancellationToken token)
    {
        var address = await Active(accountId).SingleOrDefaultAsync(row => row.Id == id, token);
        if (address is null)
        {
            return Result.Failure(NotFound());
        }

        address.IsDefault = false;
        address.DisabledAtUtc = clock.UtcNow;
        await db.SaveChangesAsync(token);
        return Result.Success();
    }

    private IQueryable<WebAddress> Active(int accountId) =>
        db.WebAddresses.Where(row => row.AccountId == accountId && row.DisabledAtUtc == null);

    private static Error NotFound() => Error.NotFound("العنوان غير موجود.", "web_address_not_found");
}
