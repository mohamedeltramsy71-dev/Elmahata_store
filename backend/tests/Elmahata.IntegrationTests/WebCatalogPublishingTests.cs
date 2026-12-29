using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.WebStore;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Promotions;
using Elmahata.Domain.Purchasing;
using Elmahata.Domain.Suppliers;
using Elmahata.Domain.WebStore;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed partial class WebCatalogPublishingTests(ApiFactory factory) : AccessTest(factory)
{
    private const string AdminCategories = "/api/v1/web-admin/categories";
    private const string AdminProducts = "/api/v1/web-admin/products";
    private const string PublicProducts = "/api/v1/store/products";
    private const string PublicSuggestions = "/api/v1/store/suggestions";
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGOwCUgBAAG8APHU9lxzAAAAAElFTkSuQmCC";

    [Fact]
    public async Task Purchased_product_requires_explicit_publication_and_only_sellable_stock_counts()
    {
        await SeedAsync();
        var owner = await ReadyOwnerAsync();
        var (product, available, unavailable, unpurchased) = await ArrangeProductAsync();
        using var admin = Factory.CreateClient();
        using var shopper = Factory.CreateClient();
        await UseTokenAsync(admin, owner);
        var category = await CreateCategoryAsync(admin, "phones");
        (await shopper.GetFromJsonAsync<PagedResult<WebCatalogProduct>>(PublicProducts, Token))!.Items.ShouldBeEmpty();

        WebListingRequest Request(params int[] variants) => new()
        {
            CategoryId = category.Id, ProductId = product, Title = "Phone", Slug = "phone", VariantIds = variants,
        };

        using var rejected = await admin.PostAsJsonAsync(AdminProducts, Request(unpurchased), Token);
        rejected.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var candidates = (await admin.GetFromJsonAsync<PagedResult<WebPublicationCandidate>>(AdminProducts + "/candidates", Token))!;
        candidates.Items.Single().Variants.Select(row => row.Id).ShouldBe(new[] { available, unavailable });
        using var draft = await admin.PostAsJsonAsync(AdminProducts, Request(available, unavailable), Token);
        draft.StatusCode.ShouldBe(HttpStatusCode.OK);
        var listing = (await draft.Content.ReadFromJsonAsync<WebListingDetails>(Token))!;
        listing.PublishedAtUtc.ShouldBeNull();
        (await shopper.GetFromJsonAsync<PagedResult<WebCatalogProduct>>(PublicProducts, Token))!.Items.ShouldBeEmpty();

        using var noImage = await admin.PostAsync(AdminProducts + $"/{listing.Id}/publish", null, Token);
        noImage.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var variant = listing.Variants.Single(option => option.VariantId == available);
        using var invalid = await UploadAsync(admin, listing.Id, variant.ListingVariantId, [1, 2, 3]);
        invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var upload = await UploadAsync(admin, listing.Id, variant.ListingVariantId, Convert.FromBase64String(Png));
        upload.StatusCode.ShouldBe(HttpStatusCode.OK);
        var photo = (await upload.Content.ReadFromJsonAsync<WebProductImageDetails>(Token))!;
        photo.IsCover.ShouldBeTrue();
        using var unpublishedImage = await shopper.GetAsync($"/api/v1/store/images/{photo.Id}", Token);
        unpublishedImage.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        using var published = await admin.PostAsync(AdminProducts + $"/{listing.Id}/publish", null, Token);
        published.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var results = (await shopper.GetFromJsonAsync<PagedResult<WebCatalogProduct>>(PublicProducts, Token))!;
        var item = results.Items.Single();
        item.Variants.Select(row => row.Available).ShouldBe(new[] { true, false });
        item.CoverImageId.ShouldBe(photo.Id);
        var photos = (await shopper.GetFromJsonAsync<WebProductImageDetails[]>(PublicProducts + $"/{listing.Id}/images", Token))!;
        photos.Single().ListingVariantId.ShouldBe(variant.ListingVariantId);
        using var read = await shopper.GetAsync($"/api/v1/store/images/{photo.Id}", Token);
        read.StatusCode.ShouldBe(HttpStatusCode.OK);
        read.Content.Headers.ContentType?.MediaType.ShouldBe("image/png");
        var publicTag = read.Headers.ETag.ShouldNotBeNull();
        publicTag.IsWeak.ShouldBeFalse();
        read.Headers.CacheControl!.Public.ShouldBeTrue();
        read.Headers.CacheControl.NoCache.ShouldBeTrue();
        read.Headers.CacheControl.NoStore.ShouldBeFalse();

        using var revalidate = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/store/images/{photo.Id}");
        revalidate.Headers.IfNoneMatch.Add(new EntityTagHeaderValue(publicTag.Tag, isWeak: true));
        using var cached = await shopper.SendAsync(revalidate, Token);
        cached.StatusCode.ShouldBe(HttpStatusCode.NotModified);
        cached.Headers.ETag.ShouldBe(publicTag);
        cached.Headers.CacheControl!.NoCache.ShouldBeTrue();
        (await cached.Content.ReadAsByteArrayAsync(Token)).ShouldBeEmpty();

        using var staffRead = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/web-admin/images/{photo.Id}");
        staffRead.Headers.IfNoneMatch.Add(publicTag);
        using var staffImage = await admin.SendAsync(staffRead, Token);
        staffImage.StatusCode.ShouldBe(HttpStatusCode.OK);
        staffImage.Headers.CacheControl!.NoStore.ShouldBeTrue();
        staffImage.Headers.ETag.ShouldBeNull();

        using var secondUpload = await UploadAsync(admin, listing.Id, variant.ListingVariantId, Convert.FromBase64String(Png));
        secondUpload.StatusCode.ShouldBe(HttpStatusCode.OK);
        var second = (await secondUpload.Content.ReadFromJsonAsync<WebProductImageDetails>(Token))!;
        second.IsCover.ShouldBeFalse();
        using var staleTag = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/store/images/{second.Id}");
        staleTag.Headers.IfNoneMatch.Add(publicTag);
        using var different = await shopper.SendAsync(staleTag, Token);
        different.StatusCode.ShouldBe(HttpStatusCode.OK);
        different.Headers.ETag.ShouldNotBeNull().ShouldNotBe(publicTag);
        using var changeCover = await admin.PutAsJsonAsync(AdminProducts + $"/{listing.Id}/images/{second.Id}",
            new { altText = "Second colour image", sortOrder = 1, isCover = true }, Token);
        changeCover.StatusCode.ShouldBe(HttpStatusCode.OK);
        var reordered = (await shopper.GetFromJsonAsync<WebProductImageDetails[]>(PublicProducts + $"/{listing.Id}/images", Token))!;
        reordered.Select(row => row.Id).ShouldBe(new[] { photo.Id, second.Id });
        reordered.Single(row => row.IsCover).Id.ShouldBe(second.Id);
        var updatedCards = (await shopper.GetFromJsonAsync<PagedResult<WebCatalogProduct>>(PublicProducts, Token))!;
        updatedCards.Items.Single().CoverImageId.ShouldBe(second.Id);
        using var removeSecond = await admin.DeleteAsync(AdminProducts + $"/{listing.Id}/images/{second.Id}", Token);
        removeSecond.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var fallbackCards = (await shopper.GetFromJsonAsync<PagedResult<WebCatalogProduct>>(PublicProducts, Token))!;
        fallbackCards.Items.Single().CoverImageId.ShouldBe(photo.Id);
        using var deleteLast = await admin.DeleteAsync(AdminProducts + $"/{listing.Id}/images/{photo.Id}", Token);
        deleteLast.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        using var hidden = await admin.DeleteAsync(AdminProducts + $"/{listing.Id}", Token);
        hidden.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await shopper.GetFromJsonAsync<PagedResult<WebCatalogProduct>>(PublicProducts, Token))!.Items.ShouldBeEmpty();
        using var hiddenRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/store/images/{photo.Id}");
        hiddenRequest.Headers.IfNoneMatch.Add(publicTag);
        using var hiddenImage = await shopper.SendAsync(hiddenRequest, Token);
        hiddenImage.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        hiddenImage.Headers.CacheControl!.NoStore.ShouldBeTrue();
    }

    [Fact]
    public async Task Proof_content_is_visible_only_to_its_store_identity_and_has_no_public_route()
    {
        await SeedAsync();
        await EnableStoreAsync();
        await using var owner = CreateScope();
        var ownerIdentity = owner.ServiceProvider.GetRequiredService<WebStoreIdentity>();
        var guest = (await ownerIdentity.CreateGuestAsync(Token)).Value;
        var ownerMedia = owner.ServiceProvider.GetRequiredService<WebPaymentProofMedia>();
        var bytes = Convert.FromBase64String(Png);
        var id = (await ownerMedia.StoreAsync(guest.Access, bytes, Token)).Value;
        (await ownerMedia.ReadAsync(guest.Access, id, Token)).Value.Bytes.ShouldBe(bytes);

        await using var other = CreateScope();
        var wrong = (await other.ServiceProvider.GetRequiredService<WebStoreIdentity>().CreateGuestAsync(Token)).Value;
        var otherMedia = other.ServiceProvider.GetRequiredService<WebPaymentProofMedia>();
        (await otherMedia.ReadAsync(wrong.Access, id, Token)).Error!.Code.ShouldBe("web_media_not_found");
        using var shopper = Factory.CreateClient();
        using var read = await shopper.GetAsync($"/api/v1/store/images/{id}", Token);
        read.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Categories_reject_cycles_and_web_staff_cannot_write_in_another_branch()
    {
        await SeedAsync();
        var owner = await ReadyOwnerAsync();
        var staff = await AddStaffAsync(UserType.WebStaff);
        await SetPermissionAsync(staff.Id, "WebCategories.View", PermissionEffect.Allow);
        var branch = await EnableStoreAsync();
        var other = await AddBranchAsync();
        using var admin = Factory.CreateClient();
        await UseTokenAsync(admin, owner);
        var root = await CreateCategoryAsync(admin, "root");
        var child = await CreateCategoryAsync(admin, "child", root.Id);
        using var cycle = await admin.PutAsJsonAsync(AdminCategories + $"/{root.Id}", Category("root", child.Id), Token);
        cycle.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var foreign = await admin.PostAsJsonAsync(AdminCategories + $"?branchId={other}", Category("foreign", root.Id), Token);
        foreign.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await UseTokenAsync(admin, staff);
        using var denied = await admin.PostAsJsonAsync(AdminCategories, Category("denied"), Token);
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        await SetPermissionAsync(staff.Id, "WebCategories.Create", PermissionEffect.Allow);
        using var wrongBranch = await admin.PostAsJsonAsync(AdminCategories + $"?branchId={other}", Category("denied"), Token);
        wrongBranch.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var correctBranch = await admin.PostAsJsonAsync(AdminCategories + $"?branchId={branch}", Category("allowed"), Token);
        correctBranch.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Discovery_uses_public_web_prices_and_stable_arabic_results()
    {
        await SeedAsync();
        var owner = await ReadyOwnerAsync();
        var (product, variant, _, _) = await ArrangeProductAsync();
        var (relatedProduct, relatedVariant, brand) = await ArrangeDiscoveryAsync(owner.Id, product, variant);
        using var admin = Factory.CreateClient();
        using var shopper = Factory.CreateClient();
        await UseTokenAsync(admin, owner);
        var category = await CreateCategoryAsync(admin, "phones");
        var first = await CreatePublishedAsync(admin, new()
        {
            ProductId = product, CategoryId = category.Id, Slug = "iphone", Title = "أيفون برو",
            FeaturedRank = 2, VariantIds = [variant], Description = "Public phone details",
        });
        var similar = await CreatePublishedAsync(admin, new()
        {
            ProductId = relatedProduct, CategoryId = category.Id, Slug = "charger", Title = "شاحن سريع",
            FeaturedRank = 1, VariantIds = [relatedVariant],
        });

        var typo = Uri.EscapeDataString("ايفنو");
        var suggestions = (await shopper.GetFromJsonAsync<WebCatalogSuggestions>(PublicSuggestions + $"?q={typo}", Token))!;
        suggestions.Search.Single().ListingId.ShouldBe(first.Id);
        suggestions.Search.Single().Slug.ShouldBe("iphone");
        var prefix = Uri.EscapeDataString("ايف");
        var matches = (await shopper.GetFromJsonAsync<PagedResult<WebCatalogProduct>>(
            PublicProducts + $"?q={prefix}&brandId={brand}&categoryId={category.Id}&maxPrice=16", Token))!;
        matches.Items.Single().FromPrice.ShouldBe(15m);
        matches.Items.Single().Description.ShouldBe("Public phone details");
        matches.Items.Single().BrandId.ShouldBe(brand);

        var searchedFeatured = (await shopper.GetFromJsonAsync<PagedResult<WebCatalogProduct>>(
            PublicProducts + "?q=phones&sort=Featured&pageSize=2", Token))!;
        searchedFeatured.TotalCount.ShouldBe(2);
        searchedFeatured.Items.Select(item => item.Id).ShouldBe(new[] { similar.Id, first.Id });

        using var response = await shopper.GetAsync(PublicProducts + "/iphone", Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var payload = await response.Content.ReadAsStringAsync(Token);
        payload.Contains("cost", StringComparison.OrdinalIgnoreCase).ShouldBeFalse();
        payload.Contains("minimum", StringComparison.OrdinalIgnoreCase).ShouldBeFalse();
        var detail = (await response.Content.ReadFromJsonAsync<WebCatalogProductDetail>(Token))!;
        detail.Product.Variants.Single().BasePrice.ShouldBe(24m);
        detail.Product.Variants.Single().UnitPrice.ShouldBe(15m);
        detail.Images.Single().ListingVariantId.ShouldBe(detail.Product.Variants.Single().ListingVariantId);

        var featured = (await shopper.GetFromJsonAsync<PagedResult<WebCatalogProduct>>(
            PublicProducts + "?sort=Featured&pageSize=1", Token))!;
        featured.Items.Single().Id.ShouldBe(similar.Id);
        var byPrice = (await shopper.GetFromJsonAsync<PagedResult<WebCatalogProduct>>(
            PublicProducts + "?sort=PriceAscending&pageSize=1", Token))!;
        byPrice.TotalCount.ShouldBe(2);
        var firstCard = byPrice.Items.Single();
        firstCard.Id.ShouldBe(first.Id);
        firstCard.FromPrice.ShouldBe(15m);
        firstCard.CoverImageId.ShouldBe(detail.Product.CoverImageId);
        firstCard.Variants.Single().Available.ShouldBe(detail.Product.Variants.Single().Available);
        var nextPricePage = (await shopper.GetFromJsonAsync<PagedResult<WebCatalogProduct>>(
            PublicProducts + "?sort=PriceAscending&pageSize=1&page=2", Token))!;
        nextPricePage.TotalCount.ShouldBe(2);
        nextPricePage.Items.Single().Id.ShouldBe(similar.Id);

        var atPrice = (await shopper.GetFromJsonAsync<PagedResult<WebCatalogProduct>>(
            PublicProducts + "?sort=PriceDescending&minPrice=15&maxPrice=15", Token))!;
        atPrice.TotalCount.ShouldBe(1);
        atPrice.Items.Single().Id.ShouldBe(first.Id);
        var pastLastPage = (await shopper.GetFromJsonAsync<PagedResult<WebCatalogProduct>>(
            PublicProducts + "?sort=PriceDescending&minPrice=15&maxPrice=15&pageSize=1&page=2", Token))!;
        pastLastPage.TotalCount.ShouldBe(1);
        pastLastPage.Items.ShouldBeEmpty();
        var related = (await shopper.GetFromJsonAsync<WebCatalogSuggestions>(PublicSuggestions + $"?listingId={first.Id}", Token))!;
        related.Related.Single().Id.ShouldBe(similar.Id);
        var excluded = (await shopper.GetFromJsonAsync<WebCatalogSuggestions>(
            PublicSuggestions + $"?listingId={first.Id}&excludeListingIds={similar.Id}", Token))!;
        excluded.Related.ShouldBeEmpty();

        Factory.Clock.Advance(TimeSpan.FromMinutes(31));
        var expired = (await shopper.GetFromJsonAsync<WebCatalogProductDetail>(PublicProducts + "/iphone", Token))!;
        expired.Product.Variants.Single().UnitPrice.ShouldBe(24m);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = await db.Branches.SingleAsync(row => row.IsMain, Token);
        var supplier = await db.Suppliers.SingleAsync(Token);
        var existingRelated = await db.WebListings.IgnoreQueryFilters().SingleAsync(row => row.Id == similar.Id, Token);
        existingRelated.FeaturedRank = 2;
        var stocklessProducts = Enumerable.Range(1, 17).Select(index =>
            new Product { Name = $"Stockless {index}", SearchText = $"STOCKLESS {index}" }).ToArray();
        db.Products.AddRange(stocklessProducts);
        await db.SaveChangesAsync(Token);
        var stocklessVariants = stocklessProducts.Select(item => Variant(item.Id, item.Name)).ToArray();
        db.ProductVariants.AddRange(stocklessVariants);
        await db.SaveChangesAsync(Token);
        var history = new PurchaseInvoice
        {
            Number = "I1-RELATED", BranchId = branch.Id, SupplierId = supplier.Id,
            InvoiceDateUtc = Factory.Clock.UtcNow, Total = stocklessVariants.Length * 20m,
        };
        foreach (var item in stocklessVariants)
        {
            history.Lines.Add(Line(item.Id, StockLocation.Goods));
            var listing = new WebListing
            {
                BranchId = branch.Id, ProductId = item.ProductId, CategoryId = category.Id,
                Slug = $"stockless-{item.Id}", Title = item.DisplayName, FeaturedRank = 1,
                PublishedAtUtc = Factory.Clock.UtcNow,
            };
            listing.Variants.Add(new WebListingVariant { BranchId = branch.Id, VariantId = item.Id, IsVisible = true });
            db.WebListings.Add(listing);
        }
        db.PurchaseInvoices.Add(history);
        await db.SaveChangesAsync(Token);

        var beyondFirstBatch = (await shopper.GetFromJsonAsync<WebCatalogSuggestions>(
            PublicSuggestions + $"?listingId={first.Id}&take=1", Token))!;
        beyondFirstBatch.Related.ShouldHaveSingleItem().Id.ShouldBe(similar.Id);
        var noAvailable = (await shopper.GetFromJsonAsync<WebCatalogSuggestions>(
            PublicSuggestions + $"?listingId={first.Id}&take=1&excludeListingIds={similar.Id}", Token))!;
        noAvailable.Related.ShouldBeEmpty();

        var cardsWithoutImages = (await shopper.GetFromJsonAsync<PagedResult<WebCatalogProduct>>(
            PublicProducts + "?q=stockless&pageSize=2", Token))!;
        cardsWithoutImages.Items.Count.ShouldBe(2);
        cardsWithoutImages.Items.ShouldAllBe(card => card.CoverImageId == null);
    }

    private async Task<(int Product, int Variant, int Brand)> ArrangeDiscoveryAsync(int actor, int product, int variant)
    {
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = await db.Branches.SingleAsync(row => row.IsMain, Token);
        var supplier = await db.Suppliers.SingleAsync(Token);
        var current = await db.Products.SingleAsync(row => row.Id == product, Token);
        var currentVariant = await db.ProductVariants.SingleAsync(row => row.Id == variant, Token);
        var brand = new Brand { Name = "Test brand" };
        var similar = new Product { Name = "Charger", SearchText = "charger", Brand = brand };
        current.Brand = brand;
        currentVariant.WebPrice = 24m;
        db.Add(similar);
        await db.SaveChangesAsync(Token);
        var extra = Variant(similar.Id, "charger");
        db.Add(extra);
        await db.SaveChangesAsync(Token);
        var now = Factory.Clock.UtcNow;
        var purchase = new PurchaseInvoice
        {
            Number = "C3-02", BranchId = branch.Id, SupplierId = supplier.Id, InvoiceDateUtc = now, Total = 20m,
        };
        purchase.Lines.Add(Line(extra.Id, StockLocation.Goods));
        db.AddRange(purchase, new StockLevel { BranchId = branch.Id, VariantId = extra.Id, Quantity = 2, UpdatedAtUtc = now });
        db.PromotionTargets.Add(new()
        {
            VariantId = variant, Mode = OfferPriceMode.FixedPrice, Value = 15m,
            Version = new()
            {
                Promotion = new() { Channel = PromotionChannel.Web, BranchId = branch.Id, Kind = PromotionKind.Product, Status = CampaignStatus.Enabled },
                VersionNo = 1, Name = "Web public price", StartsAtUtc = now, EndsAtUtc = now.AddMinutes(30),
                CreatedAtUtc = now, CreatedById = actor, PublishedAtUtc = now, DisplayPeriod = PromotionDisplayPeriod.Custom,
            },
        });
        await db.SaveChangesAsync(Token);
        return (similar.Id, extra.Id, brand.Id);
    }

    private static async Task<WebListingDetails> CreatePublishedAsync(HttpClient client, WebListingRequest request)
    {
        using var draft = await client.PostAsJsonAsync(AdminProducts, request, Token);
        draft.StatusCode.ShouldBe(HttpStatusCode.OK);
        var listing = (await draft.Content.ReadFromJsonAsync<WebListingDetails>(Token))!;
        using var upload = await UploadAsync(client, listing.Id, listing.Variants.Single().ListingVariantId, Convert.FromBase64String(Png));
        upload.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var published = await client.PostAsync(AdminProducts + $"/{listing.Id}/publish", null, Token);
        published.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        return listing;
    }

    private async Task<(int Product, int Available, int Unavailable, int Unpurchased)> ArrangeProductAsync()
    {
        var branch = await EnableStoreAsync();
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var product = new Product { Name = "Phone", SearchText = "PHONE" };
        var supplier = new Supplier { Kind = SupplierKind.Company, Name = "Supplier" };
        db.AddRange(product, supplier);
        await db.SaveChangesAsync(Token);
        var first = Variant(product.Id, "A");
        var second = Variant(product.Id, "B");
        var third = Variant(product.Id, "C");
        db.AddRange(first, second, third);
        await db.SaveChangesAsync(Token);

        var now = Factory.Clock.UtcNow;
        var invoice = new PurchaseInvoice
        {
            Number = "C1-01", BranchId = branch, SupplierId = supplier.Id, InvoiceDateUtc = now,
            Total = 40m, Status = PurchaseInvoiceStatus.Posted,
        };
        invoice.Lines.Add(Line(first.Id, StockLocation.Goods));
        invoice.Lines.Add(Line(second.Id, StockLocation.Storage));
        db.AddRange(invoice,
            new StockLevel { BranchId = branch, VariantId = first.Id, Quantity = 2, ReservedQuantity = 1, UpdatedAtUtc = now },
            new StockLevel { BranchId = branch, VariantId = second.Id, Quantity = 1, ReservedQuantity = 1, UpdatedAtUtc = now },
            new StorageLevel { BranchId = branch, VariantId = second.Id, Quantity = 2, UpdatedAtUtc = now },
            new StockLevel { BranchId = branch, VariantId = third.Id, Quantity = 5, UpdatedAtUtc = now });
        await db.SaveChangesAsync(Token);
        return (product.Id, first.Id, second.Id, third.Id);
    }

    private async Task<int> EnableStoreAsync()
    {
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = await db.Branches.SingleAsync(row => row.IsMain, Token);
        db.WebStoreSettings.Add(new WebStoreSettings { BranchId = branch.Id, Enabled = true });
        await db.SaveChangesAsync(Token);
        return branch.Id;
    }

    private async Task<int> AddBranchAsync()
    {
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = new Branch { Name = "Other catalog branch" };
        db.Branches.Add(branch);
        await db.SaveChangesAsync(Token);
        return branch.Id;
    }

    private async Task UseTokenAsync(HttpClient client, User user)
    {
        await using var scope = CreateScope();
        var staffToken = StaffTestSession.Issue(scope.ServiceProvider, user);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", staffToken.Value);
    }

    private static async Task<WebCategoryDetails> CreateCategoryAsync(HttpClient client, string slug, long? parent = null)
    {
        using var response = await client.PostAsJsonAsync(AdminCategories, Category(slug, parent), Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<WebCategoryDetails>(Token))!;
    }

    private static WebCategoryRequest Category(string name, long? parent = null) =>
        new() { Name = name, Slug = name, ParentId = parent };

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, long listing, long variant, byte[] bytes)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(bytes), "file", "photo.png");
        form.Add(new StringContent(variant.ToString(System.Globalization.CultureInfo.InvariantCulture)), "listingVariantId");
        return await client.PostAsync(AdminProducts + $"/{listing}/images", form, Token);
    }

    private static ProductVariant Variant(int product, string label) => new()
    {
        ProductId = product, DisplayName = label, SearchText = label, AttributesKey = label, SalePrice = 20m, MinSalePrice = 10m,
    };

    private static PurchaseInvoiceLine Line(int variant, StockLocation location) => new()
    {
        VariantId = variant, Location = location, Quantity = 2, UnitCost = 10m, LineTotal = 20m,
    };
}
