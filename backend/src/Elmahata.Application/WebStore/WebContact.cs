using System.ComponentModel.DataAnnotations;
using System.Net.Mail;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Customers;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed record WebContactSettingsRequest(string? WhatsAppNumber, string? ContactMailbox);
public sealed record WebContactSettingsDetails(string? WhatsAppNumber, string? ContactMailbox);
public sealed record PublicWebContact(string? WhatsAppUrl, bool CanSend);
public sealed record PostWebContactRequest(Guid SubmissionId,
    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(120, ErrorMessage = ValidationMessages.MaxLength)] string SenderName,
    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(254, ErrorMessage = ValidationMessages.MaxLength)] string ReplyTo,
    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(4000, ErrorMessage = ValidationMessages.MaxLength)] string Body);
public sealed record WebContactReceipt(Guid Id, WebContactStatus Status, DateTime? SentAtUtc);
public sealed record WebContactAdminRow(long Id, Guid PublicId, string SenderName, string ReplyTo, string Body,
    WebContactStatus Status, int Attempts, DateTime CreatedAtUtc, DateTime? SentAtUtc);

public interface IWebContactDelivery
{
    Task<bool> SendAsync(Guid messageId, string destination, string sender, string replyTo, string body, CancellationToken token);
}

public sealed class WebContact(IAppDbContext db, IWebContactDelivery delivery, IClock clock, ISaveConflictDetector conflicts)
{
    private static readonly Error Missing = Error.NotFound("رسالة التواصل غير موجودة.", "web_contact_not_found");
    private static readonly Error Invalid = Error.Validation("بيانات التواصل غير صالحة.", "web_contact_invalid");

    public async Task<Result<WebContactSettingsDetails>> SetAsync(int branch, WebContactSettingsRequest request, CancellationToken token)
    {
        var settings = await db.WebStoreSettings.SingleOrDefaultAsync(row => row.BranchId == branch, token);
        if (settings is null) return Result<WebContactSettingsDetails>.Failure(Missing);
        string? number = null;
        string? mailbox = null;
        if (!string.IsNullOrWhiteSpace(request.WhatsAppNumber) && !EgyptianPhone.TryNormalize(request.WhatsAppNumber, out number))
            return Result<WebContactSettingsDetails>.Failure(Invalid);
        if (!string.IsNullOrWhiteSpace(request.ContactMailbox))
        {
            mailbox = Address(request.ContactMailbox);
            if (mailbox is null || !mailbox.EndsWith("@gmail.com", StringComparison.OrdinalIgnoreCase))
                return Result<WebContactSettingsDetails>.Failure(Invalid);
        }
        settings.WhatsAppNumber = number;
        settings.ContactMailbox = mailbox;
        await db.SaveChangesAsync(token);
        return Result<WebContactSettingsDetails>.Success(new(number, mailbox));
    }

    public async Task<WebContactSettingsDetails?> SettingsAsync(int branch, CancellationToken token) =>
        await db.WebStoreSettings.AsNoTracking().Where(row => row.BranchId == branch)
            .Select(row => new WebContactSettingsDetails(row.WhatsAppNumber, row.ContactMailbox)).SingleOrDefaultAsync(token);

    public async Task<PublicWebContact> PublicAsync(int branch, CancellationToken token)
    {
        var settings = await SettingsAsync(branch, token);
        return new(settings?.WhatsAppNumber is string number ? $"https://wa.me/{number.TrimStart('+')}" : null,
            settings?.ContactMailbox is not null);
    }

    public async Task<Result<WebContactReceipt>> SubmitAsync(int branch, PostWebContactRequest request, CancellationToken token)
    {
        string name = request.SenderName.Trim();
        string body = request.Body.Trim();
        string? reply = Address(request.ReplyTo);
        if (request.SubmissionId == Guid.Empty || name.Length is 0 or > 120 || name.Any(char.IsControl) ||
            body.Length is 0 or > 4000 || reply is null) return Result<WebContactReceipt>.Failure(Invalid);

        var prior = await db.WebContactMessages.AsNoTracking()
            .SingleOrDefaultAsync(row => row.BranchId == branch && row.PublicId == request.SubmissionId, token);
        if (prior is not null)
            return prior.SenderName == name && prior.Body == body && prior.ReplyTo == reply
                ? Result<WebContactReceipt>.Success(Receipt(prior))
                : Result<WebContactReceipt>.Failure(Error.Conflict("مفتاح الرسالة مستخدم.", "web_contact_key_used"));

        var settings = await SettingsAsync(branch, token);
        if (settings?.ContactMailbox is not string mailbox)
            return Result<WebContactReceipt>.Failure(Error.Conflict("الإرسال غير متاح حاليًا.", "web_contact_unavailable"));

        var now = clock.UtcNow;
        var message = new WebContactMessage
        {
            BranchId = branch, PublicId = request.SubmissionId, SenderName = name, ReplyTo = reply, Body = body,
            Destination = mailbox, CreatedAtUtc = now, LastAttemptAtUtc = now, Attempts = 1, Status = WebContactStatus.Sending,
        };
        db.WebContactMessages.Add(message);
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateException error) when (conflicts.Detect(error) == SaveConflict.DuplicateValue)
        {
            return Result<WebContactReceipt>.Failure(Error.Conflict("الرسالة قيد التسجيل.", "web_contact_key_used"));
        }
        return Result<WebContactReceipt>.Success(await DeliverAsync(message, token));
    }

    public async Task<Result<WebContactReceipt>> StatusAsync(int branch, Guid id, CancellationToken token)
    {
        var row = await db.WebContactMessages.AsNoTracking().SingleOrDefaultAsync(row => row.BranchId == branch && row.PublicId == id, token);
        return row is null ? Result<WebContactReceipt>.Failure(Missing) : Result<WebContactReceipt>.Success(Receipt(row));
    }

    public async Task<IReadOnlyList<WebContactAdminRow>> ListAsync(int branch, long? before, CancellationToken token) =>
        await db.WebContactMessages.AsNoTracking().Where(row => row.BranchId == branch && (before == null || row.Id < before))
            .OrderByDescending(row => row.Id).Take(50)
            .Select(row => new WebContactAdminRow(row.Id, row.PublicId, row.SenderName, row.ReplyTo, row.Body,
                row.Status, row.Attempts, row.CreatedAtUtc, row.SentAtUtc)).ToListAsync(token);

    public async Task<Result<WebContactReceipt>> RetryAsync(int branch, long id, CancellationToken token)
    {
        var row = await db.WebContactMessages.SingleOrDefaultAsync(row => row.BranchId == branch && row.Id == id, token);
        if (row is null) return Result<WebContactReceipt>.Failure(Missing);
        if (row.Status == WebContactStatus.Sent) return Result<WebContactReceipt>.Success(Receipt(row));
        var now = clock.UtcNow;
        if (row.Status == WebContactStatus.Sending && row.LastAttemptAtUtc > now.AddMinutes(-5))
            return Result<WebContactReceipt>.Failure(Error.Conflict("الرسالة قيد الإرسال.", "web_contact_sending"));
        row.Status = WebContactStatus.Sending;
        row.LastAttemptAtUtc = now;
        row.Attempts++;
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException)
        {
            return Result<WebContactReceipt>.Failure(Error.Conflict("الرسالة قيد الإرسال.", "web_contact_sending"));
        }
        return Result<WebContactReceipt>.Success(await DeliverAsync(row, token));
    }

    private async Task<WebContactReceipt> DeliverAsync(WebContactMessage row, CancellationToken token)
    {
        bool sent = await delivery.SendAsync(row.PublicId, row.Destination, row.SenderName, row.ReplyTo, row.Body, token);
        row.Status = sent ? WebContactStatus.Sent : WebContactStatus.Failed;
        row.SentAtUtc = sent ? clock.UtcNow : null;
        await db.SaveChangesAsync(token);
        return Receipt(row);
    }

    private static string? Address(string value)
    {
        string trimmed = value.Trim();
        return trimmed.Length <= 254 && !trimmed.Any(char.IsControl) && MailAddress.TryCreate(trimmed, out var address) &&
            address.Address == trimmed ? trimmed : null;
    }

    private static WebContactReceipt Receipt(WebContactMessage row) => new(row.PublicId, row.Status, row.SentAtUtc);
}
