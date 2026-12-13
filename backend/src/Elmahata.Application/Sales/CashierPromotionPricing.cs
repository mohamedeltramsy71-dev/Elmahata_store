using System.Globalization;
using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Catalog;
using Elmahata.Application.Common;
using Elmahata.Application.Imports;
using Elmahata.Application.Promotions;
using Elmahata.Domain.Promotions;
using Elmahata.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Sales;

internal sealed record CashierPriceInput(int VariantId, int Quantity, decimal Base, decimal Minimum, decimal? Manual);

public sealed record SalePromotionLine(int LineNo, long PromotionId, long VersionId, string Name, decimal Amount);

internal sealed record CashierQuote(DateTime PricedAtUtc, SalePricing Pricing, SalePriceLine[] Prices,
    SalePromotionLine[] Promotions, string Fingerprint);

public sealed class CashierPromotionPricing(
    IAppDbContext db, IClock clock, CatalogAccess access, PromotionQuoteService offers, IPromotionBenefitLock locks, IFileHasher hasher)
{
    private static readonly Error Invalid = Error.Validation("راجع سعر القطعة وقيمة الخصم ورسوم التوصيل.", "sale_pricing_invalid");

    internal async Task<Result<CashierQuote>> QuoteAsync(
        int branch, int? customer, CashierPriceInput[] lines, decimal discount, SaleDiscountMode mode, decimal delivery,
        bool catalogChanged, IReadOnlySet<long>? lockedIds, CancellationToken token)
    {
        if (lines.Any(line => line.Manual > line.Base))
            return Result<CashierQuote>.Failure(Invalid);
        bool manual = discount > 0 || lines.Any(line => line.Manual < line.Base);
        if (manual && !await access.HasAsync("Discounts.Apply", token))
            return Result<CashierQuote>.Failure(Error.Forbidden("لا تملك صلاحية تطبيق الخصم."));

        var now = clock.UtcNow;
        var context = new PromotionContext(PromotionChannel.Store, branch, customer,
            new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Utc)));
        var ids = lines.Select(line => line.VariantId).Distinct().ToArray();
        var candidates = await offers.ProductOffersAsync(context, ids, token);
        if (lockedIds is not null && candidates.Any(offer => !lockedIds.Contains(offer.Terms.PromotionId)))
            return Result<CashierQuote>.Failure(Error.Conflict("تغيرت العروض أثناء الاعتماد. أعد معاينة السعر.", "sale_campaign_changed"));

        var byVariant = candidates.ToLookup(offer => offer.VariantId);
        try
        {
            return Result<CashierQuote>.Success(await CalculateAsync(context, now, lines, byVariant, discount, mode, delivery, token));
        }
        catch (ArgumentException) when (catalogChanged)
        {
            return Result<CashierQuote>.Success(await CalculateAsync(context, now,
                lines.Select(line => line with { Manual = null }).ToArray(), byVariant, 0m, SaleDiscountMode.Amount, delivery, token));
        }
        catch (ArgumentException)
        {
            return Result<CashierQuote>.Failure(Invalid);
        }
    }

    private async Task<CashierQuote> CalculateAsync(PromotionContext context, DateTime now, CashierPriceInput[] lines,
        ILookup<int, ProductOffer> offersByVariant, decimal discount, SaleDiscountMode mode, decimal delivery, CancellationToken token)
    {
        var winners = lines.Select(line => PromotionCalculator.BestUnitPrice(context, line.VariantId, line.Base, line.Minimum,
            offersByVariant[line.VariantId], line.Manual)).ToArray();
        var prices = lines.Select((line, index) => new SalePriceLine(index + 1, line.Quantity, line.Base,
            winners[index].UnitPrice, line.Minimum)).ToArray();
        var pricing = SaleCalculator.Calculate(prices, discount, mode, delivery);
        var versions = winners.Select(winner => winner.VersionId).OfType<long>().Distinct().ToArray();
        var names = versions.Length == 0 ? [] : await db.PromotionVersions.AsNoTracking().Where(row => versions.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, token);
        var promotions = winners.Select((winner, index) => (Winner: winner, Index: index))
            .Where(item => item.Winner.VersionId.HasValue)
            .Select(item => new SalePromotionLine(item.Index + 1, item.Winner.PromotionId!.Value,
                item.Winner.VersionId!.Value, names[item.Winner.VersionId.Value], pricing.Lines[item.Index].LineDiscount)).ToArray();
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            context.BranchId,
            context.CustomerId,
            Delivery = Canonical(pricing.DeliveryFee),
            Lines = lines.Select((line, index) => new
            {
                line.VariantId, line.Quantity, Base = Canonical(line.Base), Minimum = Canonical(line.Minimum),
                Charged = Canonical(winners[index].UnitPrice), winners[index].VersionId, winners[index].IsManual,
                InvoiceDiscount = Canonical(pricing.Lines[index].AllocatedInvoiceDiscount),
            }),
        });
        return new CashierQuote(now, pricing, prices, promotions, hasher.Hash(bytes));
    }

    private static string Canonical(decimal amount) => amount.ToString("G29", CultureInfo.InvariantCulture);

    internal async Task<IReadOnlySet<long>> LockAsync(int branch, IEnumerable<int> variants, long? original, CancellationToken token)
    {
        int[] ids = variants.Distinct().ToArray();
        // Include inactive versions so publishing an existing draft cannot add an unlocked candidate.
        long[] candidates = ids.Length == 0 ? [] : await db.PromotionTargets.AsNoTracking()
            .Where(row => ids.Contains(row.VariantId) && row.Version.Promotion.Channel == PromotionChannel.Store &&
                row.Version.Promotion.Kind == PromotionKind.Product &&
                (row.Version.Promotion.BranchId == null || row.Version.Promotion.BranchId == branch))
            .Select(row => row.Version.PromotionId).Distinct().ToArrayAsync(token);
        var uses = original is long invoice ? await Uses(invoice).AsNoTracking().ToListAsync(token) : [];
        await locks.AcquireAsync(branch, candidates.Concat(uses.Select(use => use.PromotionId!.Value)),
            [], uses.Select(use => use.Id), token);
        return candidates.ToHashSet();
    }

    internal async Task SaveAsync(SaleInvoice invoice, CashierQuote quote, CancellationToken token)
    {
        var pricing = quote.Pricing;
        var document = new PriceDocument
        {
            BranchId = invoice.BranchId, Channel = PromotionChannel.Store, SaleInvoiceId = invoice.Id,
            CustomerId = invoice.CustomerId, PricedAtUtc = quote.PricedAtUtc, QuoteFingerprint = quote.Fingerprint,
            GoodsGross = pricing.GrossGoods, GoodsNet = pricing.GoodsNet, DeliveryFee = pricing.DeliveryFee, Total = pricing.Total,
        };
        db.PriceDocuments.Add(document);
        var winners = quote.Promotions.ToDictionary(promotion => promotion.LineNo);
        long[] versionsUsed = quote.Promotions.Select(item => item.VersionId).Distinct().ToArray();
        var limited = versionsUsed.Length == 0 ? [] : await db.PromotionVersions.AsNoTracking()
            .Where(version => version.CustomerLimit != null && versionsUsed.Contains(version.Id))
            .Select(version => version.PromotionId).Distinct().ToArrayAsync(token);
        var uses = new Dictionary<long, BenefitUse>();
        foreach (long id in limited)
        {
            var use = new BenefitUse
            {
                Document = document, PromotionId = id, CustomerId = invoice.CustomerId!.Value, Status = BenefitStatus.Consumed,
                CreatedAtUtc = quote.PricedAtUtc, UpdatedAtUtc = quote.PricedAtUtc,
            };
            uses.Add(id, use);
            db.BenefitEvents.Add(new BenefitEvent
            {
                Use = use, EventKey = "sale", ToStatus = BenefitStatus.Consumed, OccurredAtUtc = quote.PricedAtUtc,
                ActorId = invoice.PostedById,
            });
        }

        if (uses.Count > 0) await db.SaveChangesAsync(token);
        foreach (var line in invoice.Lines)
        {
            var snapshot = new PriceLine
            {
                Document = document, LineNo = line.LineNo, SaleInvoiceLineId = line.Id, VariantId = line.VariantId,
                Quantity = line.Quantity, BaseUnitPrice = line.CatalogUnitPrice, ChargedUnitPrice = line.ChargedUnitPrice,
                MinUnitPriceSnapshot = line.MinimumUnitPriceSnapshot, NetAmount = line.NetAmount,
            };
            db.PriceLines.Add(snapshot);
            if (line.LineDiscount > 0m)
            {
                var promotion = winners.GetValueOrDefault(line.LineNo);
                db.DiscountAllocations.Add(new DiscountAllocation
                {
                    Line = snapshot, Source = promotion is null ? PriceDiscountSource.ManualLine : PriceDiscountSource.ProductOffer,
                    Amount = line.LineDiscount, TitleSnapshot = promotion?.Name ?? "خصم يدوي",
                    PromotionVersionId = promotion?.VersionId,
                    BenefitUseId = promotion is null ? null : uses.GetValueOrDefault(promotion.PromotionId)?.Id,
                });
            }

            if (line.AllocatedInvoiceDiscount > 0m)
                db.DiscountAllocations.Add(new DiscountAllocation
                {
                    Line = snapshot, Source = PriceDiscountSource.ManualInvoice,
                    Amount = line.AllocatedInvoiceDiscount, TitleSnapshot = "خصم الفاتورة",
                });
        }
    }

    internal async Task ReleaseAsync(long invoice, int actor, string key, bool cancelled, CancellationToken token)
    {
        var uses = await Uses(invoice).Where(use => use.Status == BenefitStatus.Consumed).ToListAsync(token);
        if (uses.Count == 0) return;
        if (!cancelled)
        {
            long[] useIds = uses.Select(use => use.Id).ToArray();
            var applied = await db.DiscountAllocations.AsNoTracking()
                .Where(row => row.BenefitUseId != null && useIds.Contains(row.BenefitUseId.Value))
                .Select(row => new { Use = row.BenefitUseId!.Value, Line = row.Line.SaleInvoiceLineId!.Value, row.Line.Quantity })
                .ToListAsync(token);
            var returned = await db.SaleReturnLines.AsNoTracking().Where(row => row.OriginalInvoiceId == invoice)
                .GroupBy(row => row.OriginalSaleLineId)
                .Select(group => new { Id = group.Key, Quantity = group.Sum(row => row.Quantity) })
                .ToDictionaryAsync(row => row.Id, row => row.Quantity, token);
            var completed = applied.GroupBy(row => row.Use)
                .Where(group => group.All(row => returned.GetValueOrDefault(row.Line) >= row.Quantity))
                .Select(group => group.Key).ToHashSet();
            uses = uses.Where(use => completed.Contains(use.Id)).ToList();
        }

        var now = clock.UtcNow;
        foreach (var use in uses)
        {
            use.Status = BenefitStatus.Released;
            use.UpdatedAtUtc = now;
            db.BenefitEvents.Add(new BenefitEvent
            {
                Use = use, EventKey = key, CorrectionKey = key, FromStatus = BenefitStatus.Consumed,
                ToStatus = BenefitStatus.Released, ActorId = actor, OccurredAtUtc = now,
            });
        }
        if (uses.Count > 0) await db.SaveChangesAsync(token);
    }

    private IQueryable<BenefitUse> Uses(long invoice) =>
        db.BenefitUses.Where(use => use.PromotionId != null && use.Document.SaleInvoiceId == invoice);
}
