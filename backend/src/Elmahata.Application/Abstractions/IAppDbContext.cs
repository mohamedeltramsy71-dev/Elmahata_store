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
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace Elmahata.Application.Abstractions;

/// <summary>The database as seen by application services.</summary>
public interface IAppDbContext
{
    DbSet<WebStoreSettings> WebStoreSettings { get; }
    DbSet<WebDeliveryRoute> WebDeliveryRoutes { get; }
    DbSet<WebGuestSession> WebGuestSessions { get; }
    DbSet<WebRequestKey> WebRequestKeys { get; }
    DbSet<WebCategory> WebCategories { get; }
    DbSet<WebCart> WebCarts { get; }
    DbSet<WebCheckoutQuote> WebCheckoutQuotes { get; }
    DbSet<WebOrder> WebOrders { get; }
    IQueryable<WebOrder> SubmittedWebOrders(int branchId, WebPrincipalKind principalKind, long principalKey, string submitKey);
    DbSet<WebReview> WebReviews { get; }
    DbSet<WebPage> WebPages { get; }
    DbSet<WebVideo> WebVideos { get; }
    DbSet<WebContactMessage> WebContactMessages { get; }
    DbSet<WebGuestGrant> WebGuestGrants { get; }
    DbSet<WebPhoneChallenge> WebPhoneChallenges { get; }
    DbSet<WebOrderAttempt> WebOrderAttempts { get; }
    DbSet<WebOrderLineSnapshot> WebOrderLineSnapshots { get; }
    DbSet<WebOrderEvent> WebOrderEvents { get; }
    DbSet<WebPaymentProof> WebPaymentProofs { get; }
    DbSet<WebRefundDue> WebRefundDues { get; }
    DbSet<WebRefundPayment> WebRefundPayments { get; }
    DbSet<WebRefusalBalance> WebRefusalBalances { get; }
    DbSet<WebReceipt> WebReceipts { get; }
    DbSet<WebFulfillment> WebFulfillments { get; }
    DbSet<WebCorrection> WebCorrections { get; }
    DbSet<WebFulfillmentLine> WebFulfillmentLines { get; }
    DbSet<WebFulfillmentUnit> WebFulfillmentUnits { get; }
    DbSet<WebPaymentProofEvent> WebPaymentProofEvents { get; }
    DbSet<WebCartItem> WebCartItems { get; }
    DbSet<WebFavorite> WebFavorites { get; }
    DbSet<WebListing> WebListings { get; }
    DbSet<WebListingVariant> WebListingVariants { get; }
    DbSet<WebMedia> WebMedia { get; }
    DbSet<WebProductImage> WebProductImages { get; }
    DbSet<WebCatalogImageContent> WebCatalogImageContents { get; }
    DbSet<WebPaymentProofContent> WebPaymentProofContents { get; }

    DbSet<ServiceCompany> ServiceProviders { get; }
    DbSet<ServiceMachine> ServiceMachines { get; }
    DbSet<ServiceOperation> ServiceOperations { get; }
    DbSet<ServiceTopUp> ServiceTopUps { get; }
    DbSet<ServiceDayClosureRevision> ServiceDayClosures { get; }

    DbSet<ShippingCompany> ShippingCompanies { get; }
    DbSet<Governorate> Governorates { get; }
    DbSet<ShippingRate> ShippingRates { get; }
    DbSet<ShippingOrder> ShippingOrders { get; }
    DbSet<ShippingEvent> ShippingEvents { get; }
    DbSet<ShipmentReturn> ShipmentReturns { get; }
    DbSet<ShipmentReturnLine> ShipmentReturnLines { get; }
    DbSet<ShippingCustomerEffect> ShippingCustomerEffects { get; }
    DbSet<CarrierBranchBalance> CarrierBranchBalances { get; }
    DbSet<CarrierEntry> CarrierEntries { get; }
    DbSet<CarrierSettlement> CarrierSettlements { get; }
    DbSet<CarrierSettlementAllocation> CarrierAllocations { get; }

    DbSet<Promotion> Promotions { get; }
    DbSet<PromotionVersion> PromotionVersions { get; }
    DbSet<PromotionTarget> PromotionTargets { get; }
    DbSet<PromotionBasketTier> BasketTiers { get; }
    DbSet<Coupon> Coupons { get; }
    DbSet<CouponVersion> CouponVersions { get; }
    DbSet<CouponDistribution> CouponDistributions { get; }
    DbSet<CouponRecipient> CouponRecipients { get; }
    DbSet<PriceDocument> PriceDocuments { get; }
    DbSet<PriceLine> PriceLines { get; }
    DbSet<DiscountAllocation> DiscountAllocations { get; }
    DbSet<BenefitUse> BenefitUses { get; }
    DbSet<BenefitEvent> BenefitEvents { get; }
    DbSet<WebBenefitReservation> WebBenefitReservations { get; }
    DbSet<WebPriceReturn> WebPriceReturns { get; }

    DbSet<FinanceActivation> FinanceActivations { get; }

    DbSet<MoneyAccount> MoneyAccounts { get; }

    DbSet<MoneyTransaction> MoneyTransactions { get; }

    DbSet<MoneyEntry> MoneyEntries { get; }

    DbSet<ExpenseCategory> ExpenseCategories { get; }

    DbSet<Expense> Expenses { get; }

    DbSet<Employee> Employees { get; }

    DbSet<SalaryTerm> SalaryTerms { get; }

    DbSet<EmployeeAdvance> EmployeeAdvances { get; }

    DbSet<PayrollRun> PayrollRuns { get; }

    DbSet<AdvanceDeduction> AdvanceDeductions { get; }

    DbSet<PayrollPayment> PayrollPayments { get; }

    DbSet<Branch> Branches { get; }

    DbSet<User> Users { get; }

    DbSet<Role> Roles { get; }

    DbSet<Permission> Permissions { get; }

    DbSet<RolePermission> RolePermissions { get; }

    DbSet<UserRole> UserRoles { get; }

    DbSet<UserPermission> UserPermissions { get; }

    DbSet<RefreshToken> RefreshTokens { get; }

    DbSet<CustomerAccount> CustomerAccounts { get; }

    DbSet<CustomerPasswordReset> CustomerPasswordResets { get; }
    DbSet<CustomerSignup> CustomerSignups { get; }
    DbSet<WebAddress> WebAddresses { get; }

    DbSet<Terminal> Terminals { get; }

    DbSet<Shift> Shifts { get; }

    DbSet<ActivityLog> ActivityLogs { get; }

    DbSet<PrintProfile> PrintProfiles { get; }

    DbSet<BarcodeLabelSettings> BarcodeLabelSettings { get; }

    DbSet<ReceiptSettings> ReceiptSettings { get; }

    DbSet<TerminalPrinter> TerminalPrinters { get; }

    DbSet<AppSetting> AppSettings { get; }

    DbSet<DocumentSequence> DocumentSequences { get; }

    DbSet<IdempotencyKey> IdempotencyKeys { get; }

    DbSet<Category> Categories { get; }

    DbSet<Brand> Brands { get; }

    DbSet<Product> Products { get; }

    DbSet<ProductOption> ProductOptions { get; }

    DbSet<VariantAttribute> VariantAttributes { get; }

    DbSet<VariantAttributeValue> VariantAttributeValues { get; }

    DbSet<ProductVariant> ProductVariants { get; }

    DbSet<ProductVariantValue> ProductVariantValues { get; }

    DbSet<ProductCode> ProductCodes { get; }

    DbSet<StockLevel> StockLevels { get; }

    DbSet<StorageLevel> StorageLevels { get; }

    DbSet<VariantBranchCost> VariantBranchCosts { get; }

    DbSet<VariantCost> VariantCosts { get; }

    DbSet<StockMovement> StockMovements { get; }

    DbSet<ProductUnit> ProductUnits { get; }

    DbSet<StockCount> StockCounts { get; }

    DbSet<StockCountLine> StockCountLines { get; }

    DbSet<StockCountUnit> StockCountUnits { get; }

    DbSet<ImportBatch> ImportBatches { get; }

    DbSet<Supplier> Suppliers { get; }

    DbSet<SupplierIdentity> SupplierIdentities { get; }

    DbSet<SupplierBranchBalance> SupplierBranchBalances { get; }

    DbSet<SupplierEntry> SupplierEntries { get; }

    DbSet<PaymentMethod> PaymentMethods { get; }

    DbSet<PurchaseInvoice> PurchaseInvoices { get; }

    DbSet<PurchaseInvoiceLine> PurchaseInvoiceLines { get; }

    DbSet<PurchaseReturn> PurchaseReturns { get; }

    DbSet<PurchaseReturnLine> PurchaseReturnLines { get; }

    DbSet<PurchaseReturnUnit> PurchaseReturnUnits { get; }

    DbSet<SupplierPayment> SupplierPayments { get; }

    DbSet<Customer> Customers { get; }
    Task<bool> TryLockCustomerPhoneForCreationAsync(string normalizedPhone, CancellationToken cancellationToken);
    IQueryable<Customer> CustomersForCreation(string normalizedPhone);

    DbSet<CustomerBranchBalance> CustomerBranchBalances { get; }

    DbSet<CustomerEntry> CustomerEntries { get; }

    DbSet<CustomerPayment> CustomerPayments { get; }

    DbSet<DamagedStockLevel> DamagedStockLevels { get; }

    DbSet<SaleInvoice> SaleInvoices { get; }

    DbSet<SaleInvoiceLine> SaleInvoiceLines { get; }

    DbSet<SaleLineUnit> SaleLineUnits { get; }

    DbSet<SaleReturn> SaleReturns { get; }

    DbSet<SaleReturnLine> SaleReturnLines { get; }

    DbSet<SaleReturnUnit> SaleReturnUnits { get; }

    DbSet<Exchange> Exchanges { get; }

    DbSet<SaleCancellation> SaleCancellations { get; }

    /// <summary>Gives access to transactions.</summary>
    DatabaseFacade Database { get; }

    /// <summary>Starts a read transaction for a result assembled from multiple queries.</summary>
    Task<IDbContextTransaction> BeginConsistentReadAsync(CancellationToken cancellationToken);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    EntityEntry<TEntity> Entry<TEntity>(TEntity entity) where TEntity : class;
}
