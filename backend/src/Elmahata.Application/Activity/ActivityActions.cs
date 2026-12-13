namespace Elmahata.Application.Activity;

/// <summary>
/// The recorded operations. Records keep these values and clients filter by them,
/// so existing values never change. Each feature adds its own.
/// </summary>
public static class ActivityActions
{
    public const string FinancePosted = "Finance.Posted";
    public const string FinanceActivated = "Finance.Activated";
    public const string WalletCreated = "Wallet.Created";
    public const string WalletUpdated = "Wallet.Updated";
    public const string ExpenseCategoryCreated = "ExpenseCategory.Created";
    public const string ExpenseCategoryUpdated = "ExpenseCategory.Updated";
    public const string UserSignedIn = "User.SignedIn";
    public const string UserLockedOut = "User.LockedOut";
    public const string UserPasswordChanged = "User.PasswordChanged";
    public const string UserCreated = "User.Created";
    public const string UserUpdated = "User.Updated";
    public const string UserActivated = "User.Activated";
    public const string UserDeactivated = "User.Deactivated";
    public const string UserPasswordReset = "User.PasswordReset";
    public const string UserPermissionsChanged = "User.PermissionsChanged";
    public const string RoleCreated = "Role.Created";
    public const string RoleUpdated = "Role.Updated";
    public const string RoleDeleted = "Role.Deleted";
    public const string BranchCreated = "Branch.Created";
    public const string BranchUpdated = "Branch.Updated";
    public const string TerminalCreated = "Terminal.Created";
    public const string TerminalUpdated = "Terminal.Updated";
    public const string TerminalPrinterChanged = "Terminal.PrinterChanged";
    public const string TerminalPrinterRemoved = "Terminal.PrinterRemoved";
    public const string ShiftOpened = "Shift.Opened";
    public const string ShiftCloseRejected = "Shift.CloseRejected";
    public const string ShiftClosed = "Shift.Closed";
    public const string SettingsUpdated = "Settings.Updated";
    public const string PrintProfileCreated = "PrintProfile.Created";
    public const string PrintProfileUpdated = "PrintProfile.Updated";
    public const string PrintProfileDeleted = "PrintProfile.Deleted";
    public const string PrintProfileDefaultChanged = "PrintProfile.DefaultChanged";
    public const string PrintProfileLogoChanged = "PrintProfile.LogoChanged";
    public const string PrintProfileLogoRemoved = "PrintProfile.LogoRemoved";
    public const string CategoryCreated = "Category.Created";
    public const string CategoryUpdated = "Category.Updated";
    public const string CategoryDeleted = "Category.Deleted";
    public const string BrandCreated = "Brand.Created";
    public const string BrandUpdated = "Brand.Updated";
    public const string BrandDeleted = "Brand.Deleted";
    public const string VariantAttributeCreated = "VariantAttribute.Created";
    public const string VariantAttributeUpdated = "VariantAttribute.Updated";
    public const string VariantAttributeValueCreated = "VariantAttributeValue.Created";
    public const string VariantAttributeValueUpdated = "VariantAttributeValue.Updated";
    public const string ProductCreated = "Product.Created";
    public const string ProductUpdated = "Product.Updated";
    public const string ProductOptionsChanged = "Product.OptionsChanged";
    public const string ProductVariantCreated = "ProductVariant.Created";
    public const string ProductVariantUpdated = "ProductVariant.Updated";
    public const string ProductCodeAdded = "ProductCode.Added";
    public const string ProductCodeUpdated = "ProductCode.Updated";
    public const string ProductCodeDeactivated = "ProductCode.Deactivated";
    public const string StockAdjusted = "Stock.Adjusted";
    public const string StockSoldBeyondStock = "Stock.SoldBeyondStock";
    public const string StockTransferred = "Stock.Transferred";
    public const string StockCountStarted = "StockCount.Started";
    public const string StockCountCancelled = "StockCount.Cancelled";
    public const string StockCountPosted = "StockCount.Posted";
    public const string ImportApplied = "Import.Applied";
    public const string PaymentMethodCreated = "PaymentMethod.Created";
    public const string PaymentMethodUpdated = "PaymentMethod.Updated";
    public const string SupplierCreated = "Supplier.Created";
    public const string SupplierUpdated = "Supplier.Updated";
    public const string SupplierDeleted = "Supplier.Deleted";
    public const string SupplierIdentityViewed = "Supplier.IdentityViewed";
    public const string SupplierIdentityImageUpdated = "Supplier.IdentityImageUpdated";
    public const string SupplierIdentityImageRemoved = "Supplier.IdentityImageRemoved";
    public const string SupplierAccountAdjusted = "Supplier.AccountAdjusted";
    public const string PurchaseInvoiceCreated = "PurchaseInvoice.Created";
    public const string PurchaseInvoiceCancelled = "PurchaseInvoice.Cancelled";
    public const string PurchaseReturnCreated = "PurchaseReturn.Created";
    public const string SupplierPaymentCreated = "SupplierPayment.Created";
    public const string SupplierPaymentVoided = "SupplierPayment.Voided";
    public const string SaleInvoicePosted = "SaleInvoice.Posted";
    public const string CustomerPaymentPosted = "CustomerPayment.Posted";
    public const string CustomerPaymentReversed = "CustomerPayment.Reversed";
    public const string SaleReturnPosted = "SaleReturn.Posted";
    public const string ExchangePosted = "Exchange.Posted";
    public const string SaleInvoiceCancelled = "SaleInvoice.Cancelled";
}
