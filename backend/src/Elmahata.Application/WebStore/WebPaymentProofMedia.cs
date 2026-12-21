using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed record WebStoredImage(string ContentType, byte[] Bytes);

/// <summary>Private storage for the payment workflow. No public reader can address these contents.</summary>
public sealed class WebPaymentProofMedia(IAppDbContext db, IClock clock, WebBranchScope scope)
{
    public async Task<Result<long>> StoreAsync(WebStoreAccess owner, byte[] bytes, CancellationToken token)
    {
        if (!ReferenceEquals(scope.Access, owner))
        {
            return Result<long>.Failure(Error.Forbidden("لا تملك صلاحية رفع هذا الملف."));
        }

        var contentType = WebImageValidation.Detect(bytes);
        if (contentType is null)
        {
            return Result<long>.Failure(Error.Validation("اختر صورة PNG أو JPEG ضمن الحجم والأبعاد المسموح بها.", "web_image_invalid"));
        }

        var media = new WebMedia
        {
            BranchId = owner.BranchId,
            Purpose = WebMediaPurpose.PaymentProof,
            ObjectKey = Guid.NewGuid(),
            ContentType = contentType,
            SizeBytes = bytes.Length,
            UploadedAtUtc = clock.UtcNow,
            OwnerAccountId = owner.PrincipalKind == WebPrincipalKind.Customer ? checked((int)owner.PrincipalKey) : null,
            OwnerSessionId = owner.PrincipalKind == WebPrincipalKind.Guest ? owner.PrincipalKey : null,
        };
        db.WebPaymentProofContents.Add(new WebPaymentProofContent { Media = media, Bytes = bytes });
        await db.SaveChangesAsync(token);
        return Result<long>.Success(media.Id);
    }

    public async Task<Result<WebStoredImage>> ReadAsync(WebStoreAccess owner, long mediaId, CancellationToken token)
    {
        if (!ReferenceEquals(scope.Access, owner))
        {
            return Missing();
        }

        var image = await db.WebPaymentProofContents.AsNoTracking()
            .Where(row => row.MediaId == mediaId && row.Media.BranchId == owner.BranchId &&
                row.Media.Purpose == WebMediaPurpose.PaymentProof &&
                ((owner.PrincipalKind == WebPrincipalKind.Customer && row.Media.OwnerAccountId == owner.PrincipalKey) ||
                 (owner.PrincipalKind == WebPrincipalKind.Guest && row.Media.OwnerSessionId == owner.PrincipalKey)))
            .Select(row => new WebStoredImage(row.Media.ContentType, row.Bytes)).SingleOrDefaultAsync(token);
        return image is null ? Missing() : Result<WebStoredImage>.Success(image);
    }

    private static Result<WebStoredImage> Missing() => Result<WebStoredImage>.Failure(
        Error.NotFound("الملف غير موجود.", "web_media_not_found"));
}
