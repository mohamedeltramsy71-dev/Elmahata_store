using Elmahata.Application.Abstractions;
using Elmahata.Application.WebStore;
using Elmahata.Domain.Activity;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Idempotency;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Imports;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Printing;
using Elmahata.Domain.Promotions;
using Elmahata.Domain.Purchasing;
using Elmahata.Domain.Sales;
using Elmahata.Domain.ServiceProviders;
using Elmahata.Domain.Settings;
using Elmahata.Domain.Shipping;
using Elmahata.Domain.Shifts;
using Elmahata.Domain.Suppliers;
using Elmahata.Domain.Terminals;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Elmahata.Infrastructure.Persistence;

public sealed class AppDbContext : DbContext, IAppDbContext
{
    private readonly ICurrentUser _currentUser;

    private readonly WebBranchScope? _webScope;

    public AppDbContext(DbContextOptions<AppDbContext> options, ICurrentUser currentUser, WebBranchScope? webScope = null)
        : base(options)
    {
        _currentUser = currentUser;
        _webScope = webScope;
    }

    public DbSet<WebStoreSettings> WebStoreSettings => Set<WebStoreSettings>();
    public DbSet<WebDeliveryRoute> WebDeliveryRoutes => Set<WebDeliveryRoute>();
    public DbSet<WebGuestSession> WebGuestSessions => Set<WebGuestSession>();
    public DbSet<WebRequestKey> WebRequestKeys => Set<WebRequestKey>();
    public DbSet<WebCategory> WebCategories => Set<WebCategory>();
    public DbSet<WebCart> WebCarts => Set<WebCart>();
    public DbSet<WebCheckoutQuote> WebCheckoutQuotes => Set<WebCheckoutQuote>();
    public DbSet<WebOrder> WebOrders => Set<WebOrder>();
    public DbSet<WebReview> WebReviews => Set<WebReview>();
    public DbSet<WebPage> WebPages => Set<WebPage>();
    public DbSet<WebVideo> WebVideos => Set<WebVideo>();
    public DbSet<WebContactMessage> WebContactMessages => Set<WebContactMessage>();
    public DbSet<WebGuestGrant> WebGuestGrants => Set<WebGuestGrant>();
    public DbSet<WebPhoneChallenge> WebPhoneChallenges => Set<WebPhoneChallenge>();
    public DbSet<WebOrderAttempt> WebOrderAttempts => Set<WebOrderAttempt>();
    public DbSet<WebOrderLineSnapshot> WebOrderLineSnapshots => Set<WebOrderLineSnapshot>();
    public DbSet<WebOrderEvent> WebOrderEvents => Set<WebOrderEvent>();
    public DbSet<WebPaymentProof> WebPaymentProofs => Set<WebPaymentProof>();
    public DbSet<WebRefundDue> WebRefundDues => Set<WebRefundDue>();
    public DbSet<WebRefundPayment> WebRefundPayments => Set<WebRefundPayment>();
    public DbSet<WebRefusalBalance> WebRefusalBalances => Set<WebRefusalBalance>();
    public DbSet<WebReceipt> WebReceipts => Set<WebReceipt>();
    public DbSet<WebFulfillment> WebFulfillments => Set<WebFulfillment>();
    public DbSet<WebCorrection> WebCorrections => Set<WebCorrection>();
    public DbSet<WebFulfillmentLine> WebFulfillmentLines => Set<WebFulfillmentLine>();
    public DbSet<WebFulfillmentUnit> WebFulfillmentUnits => Set<WebFulfillmentUnit>();
    public DbSet<WebPaymentProofEvent> WebPaymentProofEvents => Set<WebPaymentProofEvent>();
    public DbSet<WebCartItem> WebCartItems => Set<WebCartItem>();
    public DbSet<WebFavorite> WebFavorites => Set<WebFavorite>();
    public DbSet<WebListing> WebListings => Set<WebListing>();
    public DbSet<WebListingVariant> WebListingVariants => Set<WebListingVariant>();
    public DbSet<WebMedia> WebMedia => Set<WebMedia>();
    public DbSet<WebProductImage> WebProductImages => Set<WebProductImage>();
    public DbSet<WebCatalogImageContent> WebCatalogImageContents => Set<WebCatalogImageContent>();
    public DbSet<WebCatalogImageVariant> WebCatalogImageVariants => Set<WebCatalogImageVariant>();
    public DbSet<WebPaymentProofContent> WebPaymentProofContents => Set<WebPaymentProofContent>();

    public DbSet<ServiceCompany> ServiceProviders => Set<ServiceCompany>();
    public DbSet<ServiceMachine> ServiceMachines => Set<ServiceMachine>();
    public DbSet<ServiceOperation> ServiceOperations => Set<ServiceOperation>();
    public DbSet<ServiceTopUp> ServiceTopUps => Set<ServiceTopUp>();
    public DbSet<ServiceDayClosureRevision> ServiceDayClosures => Set<ServiceDayClosureRevision>();

    public DbSet<ShippingCompany> ShippingCompanies => Set<ShippingCompany>();
    public DbSet<Governorate> Governorates => Set<Governorate>();
    public DbSet<ShippingRate> ShippingRates => Set<ShippingRate>();
    public DbSet<ShippingOrder> ShippingOrders => Set<ShippingOrder>();
    public DbSet<ShippingEvent> ShippingEvents => Set<ShippingEvent>();
    public DbSet<ShipmentReturn> ShipmentReturns => Set<ShipmentReturn>();
    public DbSet<ShipmentReturnLine> ShipmentReturnLines => Set<ShipmentReturnLine>();
    public DbSet<ShippingCustomerEffect> ShippingCustomerEffects => Set<ShippingCustomerEffect>();
    public DbSet<CarrierBranchBalance> CarrierBranchBalances => Set<CarrierBranchBalance>();
    public DbSet<CarrierEntry> CarrierEntries => Set<CarrierEntry>();
    public DbSet<CarrierSettlement> CarrierSettlements => Set<CarrierSettlement>();
    public DbSet<CarrierSettlementAllocation> CarrierAllocations => Set<CarrierSettlementAllocation>();

    public DbSet<Promotion> Promotions => Set<Promotion>();
    public DbSet<PromotionVersion> PromotionVersions => Set<PromotionVersion>();
    public DbSet<PromotionTarget> PromotionTargets => Set<PromotionTarget>();
    public DbSet<PromotionBasketTier> BasketTiers => Set<PromotionBasketTier>();
    public DbSet<Coupon> Coupons => Set<Coupon>();
    public DbSet<CouponVersion> CouponVersions => Set<CouponVersion>();
    public DbSet<CouponDistribution> CouponDistributions => Set<CouponDistribution>();
    public DbSet<CouponRecipient> CouponRecipients => Set<CouponRecipient>();
    public DbSet<PriceDocument> PriceDocuments => Set<PriceDocument>();
    public DbSet<PriceLine> PriceLines => Set<PriceLine>();
    public DbSet<DiscountAllocation> DiscountAllocations => Set<DiscountAllocation>();
    public DbSet<BenefitUse> BenefitUses => Set<BenefitUse>();
    public DbSet<BenefitEvent> BenefitEvents => Set<BenefitEvent>();
    public DbSet<WebBenefitReservation> WebBenefitReservations => Set<WebBenefitReservation>();
    public DbSet<WebPriceReturn> WebPriceReturns => Set<WebPriceReturn>();

    public DbSet<FinanceActivation> FinanceActivations => Set<FinanceActivation>();

    public DbSet<MoneyAccount> MoneyAccounts => Set<MoneyAccount>();

    public DbSet<MoneyTransaction> MoneyTransactions => Set<MoneyTransaction>();

    public DbSet<MoneyEntry> MoneyEntries => Set<MoneyEntry>();

    public DbSet<ExpenseCategory> ExpenseCategories => Set<ExpenseCategory>();

    public DbSet<Expense> Expenses => Set<Expense>();

    public DbSet<Employee> Employees => Set<Employee>();

    public DbSet<SalaryTerm> SalaryTerms => Set<SalaryTerm>();

    public DbSet<EmployeeAdvance> EmployeeAdvances => Set<EmployeeAdvance>();

    public DbSet<PayrollRun> PayrollRuns => Set<PayrollRun>();

    public DbSet<AdvanceDeduction> AdvanceDeductions => Set<AdvanceDeduction>();

    public DbSet<PayrollPayment> PayrollPayments => Set<PayrollPayment>();

    public DbSet<Branch> Branches => Set<Branch>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<Permission> Permissions => Set<Permission>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<UserPermission> UserPermissions => Set<UserPermission>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<CustomerAccount> CustomerAccounts => Set<CustomerAccount>();

    public DbSet<CustomerPasswordReset> CustomerPasswordResets => Set<CustomerPasswordReset>();
    public DbSet<CustomerSignup> CustomerSignups => Set<CustomerSignup>();
    public DbSet<WebAddress> WebAddresses => Set<WebAddress>();

    public DbSet<Terminal> Terminals => Set<Terminal>();

    public DbSet<Shift> Shifts => Set<Shift>();

    public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();

    public DbSet<PrintProfile> PrintProfiles => Set<PrintProfile>();

    public DbSet<BarcodeLabelSettings> BarcodeLabelSettings => Set<BarcodeLabelSettings>();

    public DbSet<ReceiptSettings> ReceiptSettings => Set<ReceiptSettings>();

    public DbSet<TerminalPrinter> TerminalPrinters => Set<TerminalPrinter>();

    public DbSet<AppSetting> AppSettings => Set<AppSetting>();

    public DbSet<DocumentSequence> DocumentSequences => Set<DocumentSequence>();

    public DbSet<IdempotencyKey> IdempotencyKeys => Set<IdempotencyKey>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Brand> Brands => Set<Brand>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<ProductOption> ProductOptions => Set<ProductOption>();

    public DbSet<VariantAttribute> VariantAttributes => Set<VariantAttribute>();

    public DbSet<VariantAttributeValue> VariantAttributeValues => Set<VariantAttributeValue>();

    public DbSet<ProductVariant> ProductVariants => Set<ProductVariant>();

    public DbSet<ProductVariantValue> ProductVariantValues => Set<ProductVariantValue>();

    public DbSet<ProductCode> ProductCodes => Set<ProductCode>();

    public DbSet<StockLevel> StockLevels => Set<StockLevel>();

    public DbSet<StorageLevel> StorageLevels => Set<StorageLevel>();

    public DbSet<VariantBranchCost> VariantBranchCosts => Set<VariantBranchCost>();

    public DbSet<VariantCost> VariantCosts => Set<VariantCost>();

    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    public DbSet<ProductUnit> ProductUnits => Set<ProductUnit>();

    public DbSet<StockCount> StockCounts => Set<StockCount>();

    public DbSet<StockCountLine> StockCountLines => Set<StockCountLine>();

    public DbSet<StockCountUnit> StockCountUnits => Set<StockCountUnit>();

    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();

    public DbSet<Supplier> Suppliers => Set<Supplier>();

    public DbSet<SupplierIdentity> SupplierIdentities => Set<SupplierIdentity>();

    public DbSet<SupplierBranchBalance> SupplierBranchBalances => Set<SupplierBranchBalance>();

    public DbSet<SupplierEntry> SupplierEntries => Set<SupplierEntry>();

    public DbSet<PaymentMethod> PaymentMethods => Set<PaymentMethod>();

    public DbSet<PurchaseInvoice> PurchaseInvoices => Set<PurchaseInvoice>();

    public DbSet<PurchaseInvoiceLine> PurchaseInvoiceLines => Set<PurchaseInvoiceLine>();

    public DbSet<PurchaseReturn> PurchaseReturns => Set<PurchaseReturn>();

    public DbSet<PurchaseReturnLine> PurchaseReturnLines => Set<PurchaseReturnLine>();

    public DbSet<PurchaseReturnUnit> PurchaseReturnUnits => Set<PurchaseReturnUnit>();

    public DbSet<SupplierPayment> SupplierPayments => Set<SupplierPayment>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<CustomerBranchBalance> CustomerBranchBalances => Set<CustomerBranchBalance>();

    public DbSet<CustomerEntry> CustomerEntries => Set<CustomerEntry>();

    public DbSet<CustomerPayment> CustomerPayments => Set<CustomerPayment>();

    public DbSet<DamagedStockLevel> DamagedStockLevels => Set<DamagedStockLevel>();

    public DbSet<SaleInvoice> SaleInvoices => Set<SaleInvoice>();

    public DbSet<SaleInvoiceLine> SaleInvoiceLines => Set<SaleInvoiceLine>();

    public DbSet<SaleLineUnit> SaleLineUnits => Set<SaleLineUnit>();

    public DbSet<SaleReturn> SaleReturns => Set<SaleReturn>();

    public DbSet<SaleReturnLine> SaleReturnLines => Set<SaleReturnLine>();

    public DbSet<SaleReturnUnit> SaleReturnUnits => Set<SaleReturnUnit>();

    public DbSet<Exchange> Exchanges => Set<Exchange>();

    public DbSet<SaleCancellation> SaleCancellations => Set<SaleCancellation>();

    // Read by the query filters on every query, so they always follow the current user.
    private bool HasAllBranchAccess => _webScope?.BranchId is null && _currentUser.HasAllBranchAccess;

    private int? CurrentBranchId => _webScope?.BranchId is int webBranch
        ? !_currentUser.IsAuthenticated || _currentUser.HasAllBranchAccess || _currentUser.BranchId == webBranch
            ? webBranch
            : null
        : _currentUser.BranchId;

    public async Task<bool> TryLockCustomerPhoneForCreationAsync(string normalizedPhone, CancellationToken cancellationToken)
    {
        if (Database.CurrentTransaction?.GetDbTransaction().IsolationLevel != System.Data.IsolationLevel.Serializable)
        {
            return true;
        }

        // Lock the phone before the first customer read, including when no row exists.
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(normalizedPhone));
        var resource = "CustomerCreation:" + Convert.ToHexString(hash);
        var result = new Microsoft.Data.SqlClient.SqlParameter("lockResult", System.Data.SqlDbType.Int)
        {
            Direction = System.Data.ParameterDirection.Output,
        };
        await Database.ExecuteSqlInterpolatedAsync($"""
            EXEC {result} = sys.sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive',
                @LockOwner = 'Transaction', @LockTimeout = 5000;
            """, cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();
        return result.Value switch
        {
            0 or 1 => true,
            -1 or -3 => false,
            var code => throw new InvalidOperationException($"Could not acquire the customer creation lock (code {code})."),
        };
    }

    public IQueryable<WebOrder> SubmittedWebOrders(int branchId, WebPrincipalKind principalKind, long principalKey, string submitKey)
    {
        // WebRequestReplay has already claimed this exact request key. Avoid retaining a
        // range lock on a missing order while checkout waits for the stock lock.
        return WebOrders.FromSqlInterpolated($"""
            SELECT * FROM [dbo].[WebOrders] WITH (REPEATABLEREAD)
            WHERE [BranchId] = {branchId} AND [SubmitPrincipalKind] = {(int)principalKind}
                AND [SubmitPrincipalKey] = {principalKey} AND [SubmitKey] = {submitKey}
            """);
    }

    public IQueryable<Customer> CustomersForCreation(string normalizedPhone)
    {
        if (Database.CurrentTransaction?.GetDbTransaction().IsolationLevel != System.Data.IsolationLevel.Serializable)
        {
            return Customers.Where(customer => customer.NormalizedPhone == normalizedPhone);
        }

        // Keep existing rows stable, and let the unique index arbitrate inserts for absent keys.
        return Customers.FromSqlInterpolated($"""
            SELECT * FROM [dbo].[Customers] WITH (REPEATABLEREAD, INDEX([IX_Customers_NormalizedPhone]), FORCESEEK)
            WHERE [NormalizedPhone] = {normalizedPhone}
            """);
    }

    public Task<IDbContextTransaction> BeginConsistentReadAsync(CancellationToken cancellationToken) =>
        Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        ApplyQueryFilters(modelBuilder);
        ApplyCatalogFilters(modelBuilder);
        ApplyInventoryFilters(modelBuilder);
        ApplyPurchasingFilters(modelBuilder);
        ApplySalesFilters(modelBuilder);
        ApplyFinanceFilters(modelBuilder);
        ApplyPromotionFilters(modelBuilder);
        ApplyShippingFilters(modelBuilder);
        ApplyServiceProviderFilters(modelBuilder);
        ApplyWebStoreFilters(modelBuilder);
    }

    private void ApplyWebStoreFilters(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WebStoreSettings>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebDeliveryRoute>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebGuestSession>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebRequestKey>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebCategory>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebCart>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebCheckoutQuote>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebPage>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebVideo>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebContactMessage>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebReview>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebGuestGrant>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebPhoneChallenge>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebOrder>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebOrderAttempt>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebOrderLineSnapshot>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebOrderEvent>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebPaymentProof>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebRefundDue>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebRefundPayment>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebRefusalBalance>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebReceipt>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebCorrection>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebReturnLine>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.Correction.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebReturnUnit>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.Line.Correction.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebFulfillment>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebFulfillmentLine>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebFulfillmentUnit>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebPaymentProofEvent>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebCartItem>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebFavorite>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebListing>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebListingVariant>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebMedia>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebProductImage>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebCatalogImageContent>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.Media.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebCatalogImageVariant>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.Original.Media.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebPaymentProofContent>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.Media.BranchId == CurrentBranchId));
    }

    private void ApplyServiceProviderFilters(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ServiceCompany>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<ServiceMachine>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<ServiceOperation>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<ServiceTopUp>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<ServiceDayClosureRevision>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
    }

    private void ApplyShippingFilters(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ShippingOrder>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<ShippingEvent>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<ShipmentReturn>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<ShipmentReturnLine>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<ShippingCustomerEffect>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<CarrierBranchBalance>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<CarrierEntry>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<CarrierSettlement>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<CarrierSettlementAllocation>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
    }

    private void ApplyPromotionFilters(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Promotion>().HasQueryFilter(row => HasAllBranchAccess ||
            (CurrentBranchId != null && (row.BranchId == null || row.BranchId == CurrentBranchId)));
        modelBuilder.Entity<PromotionVersion>().HasQueryFilter(row => HasAllBranchAccess ||
            (CurrentBranchId != null && (row.Promotion.BranchId == null || row.Promotion.BranchId == CurrentBranchId)));
        modelBuilder.Entity<PromotionTarget>().HasQueryFilter(row => HasAllBranchAccess ||
            (CurrentBranchId != null && (row.Version.Promotion.BranchId == null || row.Version.Promotion.BranchId == CurrentBranchId)));
        modelBuilder.Entity<PromotionBasketTier>().HasQueryFilter(row => HasAllBranchAccess ||
            (CurrentBranchId != null && (row.Version.Promotion.BranchId == null || row.Version.Promotion.BranchId == CurrentBranchId)));
        modelBuilder.Entity<PriceDocument>().HasQueryFilter(row => HasAllBranchAccess ||
            (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<PriceLine>().HasQueryFilter(row => HasAllBranchAccess ||
            (CurrentBranchId != null && row.Document.BranchId == CurrentBranchId));
        modelBuilder.Entity<DiscountAllocation>().HasQueryFilter(row => HasAllBranchAccess ||
            (CurrentBranchId != null && row.Line.Document.BranchId == CurrentBranchId));
        modelBuilder.Entity<BenefitUse>().HasQueryFilter(row => HasAllBranchAccess ||
            (CurrentBranchId != null && row.Document.BranchId == CurrentBranchId));
        modelBuilder.Entity<BenefitEvent>().HasQueryFilter(row => HasAllBranchAccess ||
            (CurrentBranchId != null && row.Use.Document.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebBenefitReservation>().HasQueryFilter(row => HasAllBranchAccess ||
            (CurrentBranchId != null && row.Document.BranchId == CurrentBranchId));
        modelBuilder.Entity<WebPriceReturn>().HasQueryFilter(row => HasAllBranchAccess ||
            (CurrentBranchId != null && row.Line.Document.BranchId == CurrentBranchId));
    }

    private void ApplyFinanceFilters(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<FinanceActivation>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<MoneyAccount>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<MoneyTransaction>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<MoneyEntry>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<ExpenseCategory>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<Expense>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<SalaryTerm>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<EmployeeAdvance>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<PayrollRun>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<AdvanceDeduction>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<PayrollPayment>().HasQueryFilter(
            row => HasAllBranchAccess || (CurrentBranchId != null && row.BranchId == CurrentBranchId));
        modelBuilder.Entity<Employee>().HasQueryFilter(employee => HasAllBranchAccess
            || (CurrentBranchId != null && SalaryTerms.Any(term => term.EmployeeId == employee.Id && term.BranchId == CurrentBranchId)));
    }

    // EF Core 8 allows one filter per entity, so every filter is defined in the methods
    // below and only there.
    private void ApplyQueryFilters(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CustomerAccount>().HasQueryFilter(
            account => !account.IsDeleted);

        modelBuilder.Entity<CustomerPasswordReset>().HasQueryFilter(
            reset => !reset.CustomerAccount.IsDeleted);

        modelBuilder.Entity<Terminal>().HasQueryFilter(
            terminal => HasAllBranchAccess
                || (CurrentBranchId != null && terminal.BranchId == CurrentBranchId));

        modelBuilder.Entity<Shift>().HasQueryFilter(
            shift => HasAllBranchAccess
                || (CurrentBranchId != null && shift.BranchId == CurrentBranchId));

        modelBuilder.Entity<PrintProfile>().HasQueryFilter(
            profile => HasAllBranchAccess
                || (CurrentBranchId != null && profile.BranchId == CurrentBranchId));

        modelBuilder.Entity<BarcodeLabelSettings>().HasQueryFilter(
            settings => HasAllBranchAccess
                || (CurrentBranchId != null && settings.PrintProfile.BranchId == CurrentBranchId));

        modelBuilder.Entity<ReceiptSettings>().HasQueryFilter(
            settings => HasAllBranchAccess
                || (CurrentBranchId != null && settings.PrintProfile.BranchId == CurrentBranchId));

        modelBuilder.Entity<TerminalPrinter>().HasQueryFilter(
            printer => HasAllBranchAccess
                || (CurrentBranchId != null && printer.Terminal.BranchId == CurrentBranchId));

        modelBuilder.Entity<ActivityLog>().HasQueryFilter(
            log => HasAllBranchAccess
                || (CurrentBranchId != null && log.BranchId == CurrentBranchId));

        // Global settings are visible to everyone.
        modelBuilder.Entity<AppSetting>().HasQueryFilter(
            setting => HasAllBranchAccess
                || setting.BranchId == null
                || setting.BranchId == CurrentBranchId);
    }

    // The catalog is shared by every branch. The parts of a deleted product or variant are
    // hidden with it.
    private static void ApplyCatalogFilters(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Category>().HasQueryFilter(category => !category.IsDeleted);

        modelBuilder.Entity<Brand>().HasQueryFilter(brand => !brand.IsDeleted);

        modelBuilder.Entity<Product>().HasQueryFilter(product => !product.IsDeleted);

        modelBuilder.Entity<ProductOption>().HasQueryFilter(option => !option.Product.IsDeleted);

        modelBuilder.Entity<ProductVariant>().HasQueryFilter(
            variant => !variant.IsDeleted && !variant.Product.IsDeleted);

        modelBuilder.Entity<ProductVariantValue>().HasQueryFilter(
            link => !link.Variant.IsDeleted && !link.Variant.Product.IsDeleted);

        modelBuilder.Entity<ProductCode>().HasQueryFilter(
            code => !code.Variant.IsDeleted && !code.Variant.Product.IsDeleted);

        modelBuilder.Entity<VariantCost>().HasQueryFilter(
            cost => !cost.Variant.IsDeleted && !cost.Variant.Product.IsDeleted);
    }

    // Stock belongs to a branch. The lines of a count follow the count.
    private void ApplyInventoryFilters(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<StockLevel>().HasQueryFilter(
            level => HasAllBranchAccess
                || (CurrentBranchId != null && level.BranchId == CurrentBranchId));

        modelBuilder.Entity<StorageLevel>().HasQueryFilter(
            level => HasAllBranchAccess
                || (CurrentBranchId != null && level.BranchId == CurrentBranchId));

        modelBuilder.Entity<VariantBranchCost>().HasQueryFilter(
            cost => HasAllBranchAccess
                || (CurrentBranchId != null && cost.BranchId == CurrentBranchId));

        modelBuilder.Entity<StockMovement>().HasQueryFilter(
            movement => HasAllBranchAccess
                || (CurrentBranchId != null && movement.BranchId == CurrentBranchId));

        modelBuilder.Entity<ProductUnit>().HasQueryFilter(
            unit => HasAllBranchAccess
                || (CurrentBranchId != null && unit.BranchId == CurrentBranchId));

        modelBuilder.Entity<StockCount>().HasQueryFilter(
            count => HasAllBranchAccess
                || (CurrentBranchId != null && count.BranchId == CurrentBranchId));

        modelBuilder.Entity<ImportBatch>().HasQueryFilter(
            batch => HasAllBranchAccess
                || (CurrentBranchId != null && batch.BranchId == CurrentBranchId));

        modelBuilder.Entity<StockCountLine>().HasQueryFilter(
            line => HasAllBranchAccess
                || (CurrentBranchId != null && line.StockCount.BranchId == CurrentBranchId));

        modelBuilder.Entity<StockCountUnit>().HasQueryFilter(
            scan => HasAllBranchAccess
                || (CurrentBranchId != null && scan.StockCountLine.StockCount.BranchId == CurrentBranchId));
    }

    // Suppliers are shared company-wide; their balances, ledgers, and purchasing documents are branch-scoped.
    private void ApplyPurchasingFilters(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Supplier>().HasQueryFilter(supplier => !supplier.IsDeleted);

        modelBuilder.Entity<SupplierIdentity>().HasQueryFilter(identity => !identity.Supplier.IsDeleted);

        modelBuilder.Entity<SupplierBranchBalance>().HasQueryFilter(
            balance => HasAllBranchAccess
                || (CurrentBranchId != null && balance.BranchId == CurrentBranchId));

        modelBuilder.Entity<SupplierEntry>().HasQueryFilter(
            entry => HasAllBranchAccess
                || (CurrentBranchId != null && entry.BranchId == CurrentBranchId));

        modelBuilder.Entity<PurchaseInvoice>().HasQueryFilter(
            invoice => HasAllBranchAccess
                || (CurrentBranchId != null && invoice.BranchId == CurrentBranchId));

        modelBuilder.Entity<PurchaseInvoiceLine>().HasQueryFilter(
            line => HasAllBranchAccess
                || (CurrentBranchId != null && line.PurchaseInvoice.BranchId == CurrentBranchId));

        modelBuilder.Entity<PurchaseReturn>().HasQueryFilter(
            ret => HasAllBranchAccess
                || (CurrentBranchId != null && ret.BranchId == CurrentBranchId));

        modelBuilder.Entity<PurchaseReturnLine>().HasQueryFilter(
            line => HasAllBranchAccess
                || (CurrentBranchId != null && line.PurchaseReturn.BranchId == CurrentBranchId));

        modelBuilder.Entity<PurchaseReturnUnit>().HasQueryFilter(
            unit => HasAllBranchAccess
                || (CurrentBranchId != null && unit.PurchaseReturnLine.PurchaseReturn.BranchId == CurrentBranchId));

        modelBuilder.Entity<SupplierPayment>().HasQueryFilter(
            payment => HasAllBranchAccess
                || (CurrentBranchId != null && payment.BranchId == CurrentBranchId));
    }

    private void ApplySalesFilters(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CustomerBranchBalance>().HasQueryFilter(
            balance => HasAllBranchAccess
                || (CurrentBranchId != null && balance.BranchId == CurrentBranchId));

        modelBuilder.Entity<CustomerEntry>().HasQueryFilter(
            entry => HasAllBranchAccess
                || (CurrentBranchId != null && entry.BranchId == CurrentBranchId));

        modelBuilder.Entity<CustomerPayment>().HasQueryFilter(
            payment => HasAllBranchAccess
                || (CurrentBranchId != null && payment.BranchId == CurrentBranchId));

        modelBuilder.Entity<DamagedStockLevel>().HasQueryFilter(
            level => HasAllBranchAccess
                || (CurrentBranchId != null && level.BranchId == CurrentBranchId));

        modelBuilder.Entity<SaleInvoice>().HasQueryFilter(
            invoice => HasAllBranchAccess
                || (CurrentBranchId != null && invoice.BranchId == CurrentBranchId));

        modelBuilder.Entity<SaleInvoiceLine>().HasQueryFilter(
            line => HasAllBranchAccess
                || (CurrentBranchId != null && line.Invoice.BranchId == CurrentBranchId));

        modelBuilder.Entity<SaleLineUnit>().HasQueryFilter(
            unit => HasAllBranchAccess
                || (CurrentBranchId != null && unit.SaleLine.Invoice.BranchId == CurrentBranchId));

        modelBuilder.Entity<SaleReturn>().HasQueryFilter(
            ret => HasAllBranchAccess
                || (CurrentBranchId != null && ret.BranchId == CurrentBranchId));

        modelBuilder.Entity<SaleReturnLine>().HasQueryFilter(
            line => HasAllBranchAccess
                || (CurrentBranchId != null && line.Return.BranchId == CurrentBranchId));

        modelBuilder.Entity<SaleReturnUnit>().HasQueryFilter(
            unit => HasAllBranchAccess
                || (CurrentBranchId != null && unit.ReturnLine.Return.BranchId == CurrentBranchId));

        modelBuilder.Entity<Exchange>().HasQueryFilter(
            exchange => HasAllBranchAccess
                || (CurrentBranchId != null && exchange.BranchId == CurrentBranchId));

        modelBuilder.Entity<SaleCancellation>().HasQueryFilter(
            cancellation => HasAllBranchAccess
                || (CurrentBranchId != null && cancellation.BranchId == CurrentBranchId));
    }
}
