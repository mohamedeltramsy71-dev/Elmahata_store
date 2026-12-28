using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.WebStore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StoreCartController(WebStoreIdentity identity, WebCarts carts, WebCheckout checkout, WebOrders orders, WebOrderLifecycle lifecycle, WebPaymentProofs proofs,
    WebCatalogScope catalogScope, WebReviewAccess reviewAccess, WebReviews reviews) : ApiControllerBase
{
    private const string Path = "~/api/v1/store/cart";
    private const string GuestCookie = "elmahata_store_guest";
    private const string CookiePath = "/api/v1/store";
    private static readonly Error InvalidSession = Error.Unauthorized("جلسة المتجر غير صالحة.", "web_identity_invalid");

    [AllowAnonymous]
    [HttpGet(Path)]
    public async Task<ActionResult<WebCartDetails>> Get(CancellationToken token)
    {
        var owner = await OwnerAsync(createGuest: true, token);
        return owner.IsSuccess ? await carts.ReadAsync(owner.Value, token) : owner.Error.ToResponse();
    }

    [AllowAnonymous]
    [HttpPut(Path + "/items/{id:long}")]
    public async Task<ActionResult<WebCartDetails>> Set(long id, WebCartQuantityRequest request, CancellationToken token)
    {
        var owner = await OwnerAsync(createGuest: true, token);
        if (owner.IsFailure)
        {
            return owner.Error.ToResponse();
        }

        var result = await carts.SetAsync(owner.Value, id, request.Quantity, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [AllowAnonymous]
    [HttpDelete(Path + "/items/{id:long}")]
    public async Task<IActionResult> Remove(long id, CancellationToken token)
    {
        var owner = await OwnerAsync(createGuest: false, token);
        if (owner.IsFailure)
        {
            return owner.Error.ToResponse();
        }

        await carts.RemoveAsync(owner.Value, id, token);
        return NoContent();
    }

    [AllowAnonymous]
    [HttpGet(Path + "/suggestions")]
    public async Task<ActionResult<WebCatalogSuggestions>> Suggestions(CancellationToken token)
    {
        var owner = await OwnerAsync(createGuest: true, token);
        if (owner.IsFailure)
        {
            return owner.Error.ToResponse();
        }

        var result = await carts.SuggestionsAsync(owner.Value, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [CustomerSessionRequired]
    [HttpGet(Path + "/merge")]
    public async Task<ActionResult<WebCartMergePreview>> PreviewMerge(CancellationToken token)
    {
        var account = await identity.ResolveCustomerAsync(CustomerSessionAuthentication.AccountId(User), token);
        if (account.IsFailure)
        {
            return account.Error.ToResponse();
        }

        var result = await carts.PreviewMergeAsync(account.Value, Request.Cookies[GuestCookie], token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [CustomerSessionRequired]
    [HttpPost(Path + "/merge")]
    public async Task<ActionResult<WebCartDetails>> Merge(WebCartMergeRequest request, CancellationToken token)
    {
        var account = await identity.ResolveCustomerAsync(CustomerSessionAuthentication.AccountId(User), token);
        if (account.IsFailure)
        {
            return account.Error.ToResponse();
        }

        var result = await carts.MergeAsync(account.Value, Request.Cookies[GuestCookie], request, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [AllowAnonymous]
    [HttpPost("~/api/v1/store/checkout/quote")]
    public async Task<ActionResult<WebCheckoutDetails>> Quote(WebCheckoutRequest request, CancellationToken token)
    {
        var owner = await OwnerAsync(createGuest: false, token);
        if (owner.IsFailure)
        {
            return owner.Error.ToResponse();
        }

        var result = await checkout.QuoteAsync(owner.Value, request, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [AllowAnonymous]
    [HttpPost("~/api/v1/store/checkout/quote/{id:guid}/validate")]
    public async Task<ActionResult<WebCheckoutDetails>> ValidateQuote(Guid id, CancellationToken token)
    {
        var owner = await OwnerAsync(createGuest: false, token);
        if (owner.IsFailure)
        {
            return owner.Error.ToResponse();
        }

        var result = await checkout.ValidateAsync(owner.Value, id, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [CustomerSessionRequired]
    [HttpGet("~/api/v1/store/me/coupons")]
    public async Task<ActionResult<IReadOnlyList<WebAssignedCoupon>>> Coupons(CancellationToken token)
    {
        var owner = await identity.ResolveCustomerAsync(CustomerSessionAuthentication.AccountId(User), token);
        return owner.IsSuccess ? Ok(await checkout.AssignedCouponsAsync(owner.Value, token)) : owner.Error.ToResponse();
    }

    [AllowAnonymous]
    [HttpPost("~/api/v1/store/orders")]
    public async Task<ActionResult<WebOrderDetails>> SubmitOrder(WebSubmitOrderRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? key, CancellationToken token)
    {
        var owner = await OwnerAsync(createGuest: false, token);
        if (owner.IsFailure)
        {
            return owner.Error.ToResponse();
        }

        var result = await orders.SubmitAsync(owner.Value, request.QuoteId, key ?? string.Empty, token);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error.ToResponse();
    }

    [CustomerSessionRequired]
    [HttpGet("~/api/v1/store/orders")]
    public async Task<ActionResult<WebOrderListPage>> MyOrders([FromQuery] Guid? before,
        [FromQuery] int pageSize = 20, CancellationToken token = default)
    {
        var owner = await identity.ResolveCustomerAsync(CustomerSessionAuthentication.AccountId(User), token);
        if (owner.IsFailure) return owner.Error.ToResponse();
        var result = await orders.ListAsync(owner.Value, before, pageSize, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [AllowAnonymous]
    [HttpGet("~/api/v1/store/orders/{id:guid}")]
    public async Task<ActionResult<WebOrderDetails>> GetOrder(Guid id, CancellationToken token)
    {
        var owner = await OwnerAsync(createGuest: false, token);
        if (owner.IsFailure)
        {
            return owner.Error.ToResponse();
        }

        var result = await orders.GetAsync(owner.Value, id, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [AllowAnonymous]
    [HttpPost("~/api/v1/store/orders/{id:guid}/cancel")]
    public async Task<ActionResult<WebOrderChange>> CancelOrder(Guid id,
        [FromHeader(Name = "Idempotency-Key")] string? key, CancellationToken token)
    {
        var owner = await OwnerAsync(createGuest: false, token);
        if (owner.IsFailure) return owner.Error.ToResponse();
        var result = await lifecycle.CancelAsync(owner.Value, id, key ?? string.Empty, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [AllowAnonymous]
    [HttpPost("~/api/v1/store/orders/{id:guid}/accept-quote")]
    public async Task<ActionResult<WebOrderChange>> AcceptQuote(Guid id, WebOrderAcceptQuoteRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? key, CancellationToken token)
    {
        var owner = await OwnerAsync(createGuest: false, token);
        if (owner.IsFailure) return owner.Error.ToResponse();
        var result = await lifecycle.AcceptAsync(owner.Value, id, request.QuoteId, key ?? string.Empty, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [AllowAnonymous]
    [HttpPost("~/api/v1/store/orders/{id:guid}/payment-proofs")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(WebPaymentProofs.MaxImageBytes + 65536)]
    [RequestFormLimits(MultipartBodyLengthLimit = WebPaymentProofs.MaxImageBytes)]
    public async Task<ActionResult<WebProofDetails>> SubmitProof(Guid id, IFormFile? file, [FromForm] long walletId,
        [FromForm] decimal amount, [FromForm] string? transferReference,
        [FromHeader(Name = "Idempotency-Key")] string? key, CancellationToken token)
    {
        var owner = await OwnerAsync(createGuest: false, token);
        if (owner.IsFailure) return owner.Error.ToResponse();
        if (file is null || file.Length is <= 0 or > WebPaymentProofs.MaxImageBytes)
            return Error.Validation("ارفع صورة إثبات صالحة.", "web_image_invalid").ToResponse();

        using var image = new MemoryStream((int)file.Length);
        await file.CopyToAsync(image, token);
        var result = await proofs.SubmitAsync(owner.Value, id, key ?? string.Empty, walletId, amount,
            transferReference ?? string.Empty, image.ToArray(), token);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error.ToResponse();
    }

    [AllowAnonymous]
    [HttpGet("~/api/v1/store/orders/{id:guid}/payment-proofs")]
    public async Task<ActionResult<IReadOnlyList<WebProofDetails>>> ListProofs(Guid id, CancellationToken token)
    {
        var owner = await OwnerAsync(createGuest: false, token);
        if (owner.IsFailure) return owner.Error.ToResponse();
        var result = await proofs.OwnerListAsync(owner.Value, id, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [AllowAnonymous]
    [HttpGet("~/api/v1/store/orders/{id:guid}/payment-wallets")]
    public async Task<ActionResult<IReadOnlyList<WebProofWallet>>> ListPaymentWallets(Guid id, CancellationToken token)
    {
        var owner = await OwnerAsync(createGuest: false, token);
        if (owner.IsFailure) return owner.Error.ToResponse();
        var result = await proofs.WalletsAsync(owner.Value, id, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [AllowAnonymous]
    [HttpPost("~/api/v1/store/orders/{id:guid}/tracking-grant")]
    public async Task<ActionResult<WebOrderGrant>> IssueTracking(Guid id, CancellationToken token)
    {
        var owner = await OwnerAsync(createGuest: false, token);
        if (owner.IsFailure) return owner.Error.ToResponse();
        var result = await reviewAccess.IssueTrackingAsync(owner.Value, id, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [AllowAnonymous]
    [HttpPost("~/api/v1/store/orders/{id:guid}/reviews")]
    public async Task<ActionResult<PublicWebReview>> Review(Guid id, PostWebReviewRequest request,
        [FromHeader(Name = "X-Order-Grant")] string? grant, CancellationToken token)
    {
        if (!string.IsNullOrEmpty(grant))
        {
            var branch = await catalogScope.PublicAsync(token);
            if (branch.IsFailure) return branch.Error.ToResponse();
            var granted = await reviews.PostAsync(branch.Value, id, null, grant, request, token);
            return granted.IsSuccess ? Ok(granted.Value) : granted.Error.ToResponse();
        }

        var owner = await OwnerAsync(createGuest: false, token);
        if (owner.IsFailure) return owner.Error.ToResponse();
        var result = await reviews.PostAsync(owner.Value.BranchId, id, owner.Value, null, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [AllowAnonymous]
    [HttpGet("~/api/v1/store/orders/{id:guid}/review-products")]
    public async Task<ActionResult<IReadOnlyList<int>>> ReviewProducts(Guid id,
        [FromHeader(Name = "X-Order-Grant")] string? grant, CancellationToken token)
    {
        if (!string.IsNullOrEmpty(grant))
        {
            var branch = await catalogScope.PublicAsync(token);
            if (branch.IsFailure) return branch.Error.ToResponse();
            var granted = await reviews.ReviewProductsAsync(branch.Value, id, null, grant, token);
            return granted.IsSuccess ? Ok(granted.Value) : granted.Error.ToResponse();
        }

        var owner = await OwnerAsync(createGuest: false, token);
        if (owner.IsFailure) return owner.Error.ToResponse();
        var result = await reviews.ReviewProductsAsync(owner.Value.BranchId, id, owner.Value, null, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    private async Task<Result<WebStoreAccess>> OwnerAsync(bool createGuest, CancellationToken token)
    {
        if (Request.Headers.ContainsKey("Authorization"))
        {
            var authentication = await HttpContext.AuthenticateAsync(CustomerSessionAuthentication.SchemeName);
            return authentication.Succeeded
                ? await identity.ResolveCustomerAsync(CustomerSessionAuthentication.AccountId(authentication.Principal!), token)
                : Result<WebStoreAccess>.Failure(InvalidSession);
        }

        if (!HttpMethods.IsGet(Request.Method) && !RefreshCookie.IsWebClient(Request))
        {
            return Result<WebStoreAccess>.Failure(InvalidSession);
        }

        if (Request.Cookies.TryGetValue(GuestCookie, out var secret))
        {
            var existing = await identity.ResolveGuestAsync(secret, token);
            if (existing.IsSuccess || !HttpMethods.IsGet(Request.Method) || existing.Error.Code != InvalidSession.Code)
            {
                return existing;
            }
        }

        if (!createGuest)
        {
            return Result<WebStoreAccess>.Failure(InvalidSession);
        }

        var guest = await identity.CreateGuestAsync(token);
        if (guest.IsFailure)
        {
            return Result<WebStoreAccess>.Failure(guest.Error);
        }

        Response.Cookies.Append(GuestCookie, guest.Value.Token, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = CookiePath,
            Expires = new DateTimeOffset(DateTime.SpecifyKind(guest.Value.ExpiresAtUtc, DateTimeKind.Utc)),
        });
        return Result<WebStoreAccess>.Success(guest.Value.Access);
    }
}
