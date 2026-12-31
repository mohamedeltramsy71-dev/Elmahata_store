using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Customers;
using Elmahata.Application.Numbering;
using Elmahata.Application.Promotions;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Shipping;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class WebSubmitOrderRequest
{
    public Guid QuoteId { get; init; }
}

public sealed record WebOrderDetails(Guid Id, string Number, WebOrderStatus Status, DateTime SubmittedAtUtc,
    DateTime ExpiresAtUtc, WebCheckoutAddress Address, WebCheckoutShipping Shipping,
    IReadOnlyList<WebCheckoutLine> Lines, decimal GoodsNet, decimal Total, WebCheckoutDetails? ProposedQuote = null, WebOrderMoney? Payments = null, WebShipmentTracking? Shipment = null);

public sealed record WebOrderListItem(Guid Id, string Number, WebOrderStatus Status, DateTime SubmittedAtUtc, decimal Total);
public sealed record WebOrderListPage(IReadOnlyList<WebOrderListItem> Items, Guid? NextBefore);

public sealed record WebShipmentTracking(string Number, ShippingStatus Status, string? TrackingNo,
    DateTime? DispatchedAtUtc, DateTime? DeliveredAtUtc);

public sealed class WebOrders(IAppDbContext db, WebCarts carts, WebCheckout checkout, WebStoreConfiguration store,
    WebRequestReplay replay, WebOrderBenefits benefits, CustomerService customers, IDocumentNumberService numbering, WebOrderPayments payments)
{
    private static readonly Error Missing = Error.NotFound("طلب المتجر غير متاح.", "web_order_not_found");
    private static readonly Error Changed = Error.Conflict("معاينة الطلب اتغيرت. اطلب معاينة جديدة.", "web_quote_changed");

    public async Task<Result<WebOrderDetails>> SubmitAsync(WebStoreAccess owner, Guid quoteId, string key, CancellationToken token)
    {
        carts.EnsureAccess(owner);
        if (quoteId == Guid.Empty)
        {
            return Result<WebOrderDetails>.Failure(Error.Validation("معرّف المعاينة مطلوب.", "web_quote_required"));
        }

        var replayed = await replay.ExecuteAsync(owner, "submit-order", key, quoteId.ToByteArray(),
            () => CreateAsync(owner, quoteId, key, token), token, consistentReads: true);
        if (replayed.IsFailure)
        {
            return Result<WebOrderDetails>.Failure(replayed.Error);
        }

        return await ReadAsync(owner, Owned(owner).Where(row => row.Id == replayed.Value.ResourceId), token);
    }

    public Task<Result<WebOrderDetails>> GetAsync(WebStoreAccess owner, Guid id, CancellationToken token) =>
        ReadAsync(owner, Owned(owner).Where(row => row.PublicId == id), token);

    public async Task<Result<WebOrderListPage>> ListAsync(WebStoreAccess owner, Guid? before, int pageSize, CancellationToken token)
    {
        var owned = Owned(owner).AsNoTracking();
        if (owner.PrincipalKind != WebPrincipalKind.Customer)
            return Result<WebOrderListPage>.Failure(Error.Unauthorized("سجّل الدخول لعرض طلباتك.", "web_identity_invalid"));

        if (pageSize is < 1 or > 100)
            return Result<WebOrderListPage>.Failure(Error.Validation("حجم الصفحة لازم يكون بين 1 و100.", "web_order_page_size_invalid"));

        if (before is Guid cursor)
        {
            var lastId = await owned.Where(row => row.PublicId == cursor).Select(row => (long?)row.Id).SingleOrDefaultAsync(token);
            if (lastId is not long id) return Result<WebOrderListPage>.Failure(Missing);
            owned = owned.Where(row => row.Id < id);
        }

        var rows = await (from order in owned
                          join attempt in db.WebOrderAttempts.AsNoTracking() on order.Id equals attempt.OrderId
                          join price in db.PriceDocuments.IgnoreQueryFilters().AsNoTracking() on attempt.PriceDocumentId equals price.Id
                          where attempt.BranchId == owner.BranchId && price.BranchId == owner.BranchId &&
                              attempt.AttemptNo == order.Attempts.Max(row => row.AttemptNo)
                          orderby order.Id descending
                          select new WebOrderListItem(order.PublicId, order.Number, order.Status, order.SubmittedAtUtc, price.Total))
            .Take(pageSize + 1).ToListAsync(token);

        var items = rows.Take(pageSize).ToArray();
        Guid? next = rows.Count > pageSize ? items[^1].Id : null;
        return Result<WebOrderListPage>.Success(new(items, next));
    }

    private async Task<Result<WebRequestResult>> CreateAsync(WebStoreAccess owner, Guid quoteId, string key, CancellationToken token)
    {
        var previousOrders = db.SubmittedWebOrders(owner.BranchId, owner.PrincipalKind, owner.PrincipalKey, key);
        var prior = await Owned(owner, previousOrders).AsNoTracking().SingleOrDefaultAsync(token);
        if (prior is not null)
        {
            return prior.SubmittedQuoteId == quoteId
                ? Result<WebRequestResult>.Success(new(prior.Id, 201))
                : Result<WebRequestResult>.Failure(Error.Conflict("تغيّر محتوى الطلب للمفتاح نفسه.", "web_request_key_reused"));
        }

        var prepared = await checkout.PrepareAsync(owner, quoteId, token, forSubmission: true);
        if (prepared.IsFailure)
        {
            return Result<WebRequestResult>.Failure(prepared.Error);
        }

        var (quote, details, request) = prepared.Value;
        var hold = await store.NewHoldAsync(token);
        if (hold.IsFailure)
        {
            return Result<WebRequestResult>.Failure(hold.Error);
        }

        var customerId = owner.CustomerId;
        if (customerId is null)
        {
            var customer = await customers.CreateAsync(new CreateCustomerRequest
            {
                FullName = details.Address.RecipientName, Phone = details.Address.Phone,
            }, token);
            if (customer.IsFailure)
            {
                return Result<WebRequestResult>.Failure(customer.Error);
            }

            customerId = customer.Value.Customer.Id;
        }

        var attemptKey = Guid.NewGuid();
        var accountId = quote.AccountId;
        var reserved = await benefits.ReserveBenefitsAsync(new(new(owner.BranchId, accountId), attemptKey),
            request, details.Fingerprint, hold.Value.ExpiresAtUtc, token);
        if (reserved.IsFailure)
        {
            return Result<WebRequestResult>.Failure(reserved.Error);
        }

        var priceDocument = reserved.Value.PriceDocumentId;
        var priceLines = await db.PriceLines.IgnoreQueryFilters().AsNoTracking()
            .Where(row => row.PriceDocumentId == priceDocument).OrderBy(row => row.LineNo).ToArrayAsync(token);
        var options = await carts.OptionsAsync(owner.BranchId, details.Lines.Select(row => row.ListingVariantId).Distinct().ToArray(), token);
        if (priceLines.Length != details.Lines.Count || details.Lines.Any(row => !options.ContainsKey(row.ListingVariantId)))
        {
            return Result<WebRequestResult>.Failure(Changed);
        }

        var variantIds = priceLines.Select(row => row.VariantId).Distinct().ToArray();
        var policies = await db.ProductVariants.AsNoTracking().Where(row => variantIds.Contains(row.Id))
            .Select(row => new
            {
                row.Id,
                Sku = row.Codes.Where(code => code.IsActive && code.IsPrimary).OrderBy(code => code.Id)
                    .Select(code => code.Code).FirstOrDefault(),
                row.Product.ReturnAllowed, row.Product.ReturnDays, row.Product.ExchangeDays,
                row.Product.WarrantyDays, row.Product.PolicyNotes,
            }).ToDictionaryAsync(row => row.Id, token);
        if (policies.Count != variantIds.Length)
        {
            return Result<WebRequestResult>.Failure(Changed);
        }

        var submitted = hold.Value.SubmittedAtUtc;
        var order = new WebOrder
        {
            BranchId = owner.BranchId, PublicId = Guid.NewGuid(), CustomerId = customerId.Value,
            AccountId = accountId, GuestSessionId = quote.GuestSessionId, SubmittedQuoteId = quote.Id,
            SubmitPrincipalKind = owner.PrincipalKind, SubmitPrincipalKey = owner.PrincipalKey, SubmitKey = key,
            Status = WebOrderStatus.PendingReview, SubmittedAtUtc = submitted, ExpiresAtUtc = hold.Value.ExpiresAtUtc,
            HoldMinutesSnapshot = hold.Value.HoldMinutes,
        };
        var attempt = new WebOrderAttempt
        {
            BranchId = owner.BranchId, AttemptNo = 1, IsCurrent = true, WebOrderKey = attemptKey,
            PriceDocumentId = priceDocument, AcceptedQuoteId = quote.Id, AcceptedAtUtc = submitted,
            QuoteFingerprint = details.Fingerprint, CompanyId = details.Shipping.CompanyId,
            GovernorateId = details.Shipping.GovernorateId, RateId = details.Shipping.RateId,
            Snapshot = JsonSerializer.Serialize(details with { Extras = [] }),
        };
        for (var index = 0; index < priceLines.Length; index++)
        {
            var listing = details.Lines[index];
            var option = options[listing.ListingVariantId];
            var price = priceLines[index];
            if (price.VariantId != option.VariantId || price.Quantity != listing.Quantity || price.IsBasketExtra != listing.IsExtra)
            {
                return Result<WebRequestResult>.Failure(Changed);
            }

            var policy = policies[price.VariantId];
            attempt.Lines.Add(new WebOrderLineSnapshot
            {
                BranchId = owner.BranchId, PriceLineId = price.Id, ListingVariantId = option.Id,
                ProductName = option.Title, VariantLabel = option.Name, Sku = policy.Sku,
                PolicySnapshot = JsonSerializer.Serialize(new { policy.ReturnAllowed, policy.ReturnDays,
                    policy.ExchangeDays, policy.WarrantyDays, policy.PolicyNotes }),
            });
        }

        order.Attempts.Add(attempt);
        order.Events.Add(new WebOrderEvent
        {
            BranchId = owner.BranchId, EventKey = "submitted", Kind = "Submitted", ToStatus = order.Status,
            OccurredAtUtc = submitted, ActorKind = (WebOrderActorKind)owner.PrincipalKind, AccountId = accountId,
        });
        db.Entry(quote).State = EntityState.Unchanged;
        quote.AcceptedAtUtc = submitted;
        order.Number = (await numbering.NextAsync(owner.BranchId, DocumentType.WebOrder, token)).Text;
        db.WebOrders.Add(order);
        await db.SaveChangesAsync(token);
        return Result<WebRequestResult>.Success(new(order.Id, 201));
    }

    private IQueryable<WebOrder> Owned(WebStoreAccess owner, IQueryable<WebOrder>? source = null)
    {
        carts.EnsureAccess(owner);
        var orders = (source ?? db.WebOrders).Where(row => row.BranchId == owner.BranchId);
        return owner.PrincipalKind == WebPrincipalKind.Customer
            ? orders.Where(row => row.AccountId == owner.PrincipalKey && row.GuestSessionId == null)
            : orders.Where(row => row.GuestSessionId == owner.PrincipalKey && row.AccountId == null);
    }

    private async Task<Result<WebOrderDetails>> ReadAsync(WebStoreAccess owner, IQueryable<WebOrder> orders, CancellationToken token)
    {
        carts.EnsureAccess(owner);
        var record = await (from order in orders.AsNoTracking()
                            join attempt in db.WebOrderAttempts.AsNoTracking() on order.Id equals attempt.OrderId
                            where attempt.BranchId == owner.BranchId && attempt.AttemptNo == order.Attempts.Max(row => row.AttemptNo)
                            select new { order.Id, order.PublicId, order.Number, order.Status, order.SubmittedAtUtc,
                                order.ExpiresAtUtc, order.PendingQuoteId, attempt.Snapshot }).SingleOrDefaultAsync(token);
        if (record is null)
        {
            return Result<WebOrderDetails>.Failure(Missing);
        }

        var snapshot = JsonSerializer.Deserialize<WebCheckoutDetails>(record.Snapshot)!;
        var proposal = record.PendingQuoteId is Guid pending
            ? await db.WebCheckoutQuotes.AsNoTracking().Where(row => row.Id == pending && row.BranchId == owner.BranchId)
                .Select(row => row.Snapshot).SingleOrDefaultAsync(token)
            : null;
        var money = await payments.ReadAsync(owner.BranchId, record.Id, token);
        var shipment = await (from fulfillment in db.WebFulfillments.AsNoTracking()
                              join parcel in db.ShippingOrders.AsNoTracking() on fulfillment.ShippingOrderId equals parcel.Id
                              where fulfillment.BranchId == owner.BranchId && fulfillment.OrderId == record.Id &&
                                  parcel.BranchId == owner.BranchId
                              select new WebShipmentTracking(parcel.Number, parcel.Status, parcel.TrackingNo,
                                  parcel.DispatchedAtUtc, parcel.DeliveredAtUtc)).SingleOrDefaultAsync(token);
        return Result<WebOrderDetails>.Success(new(record.PublicId, record.Number, record.Status, record.SubmittedAtUtc,
            record.ExpiresAtUtc, snapshot.Address, snapshot.Shipping, snapshot.Lines, snapshot.GoodsNet, snapshot.Total, proposal is null ? null : JsonSerializer.Deserialize<WebCheckoutDetails>(proposal), money, shipment));
    }
}
