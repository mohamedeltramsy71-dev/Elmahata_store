namespace Elmahata.Application.Common;

/// <summary>
/// Stable codes returned to clients. Clients depend on them, so existing values never change.
/// Feature specific codes are added together with their feature.
/// </summary>
public static class ErrorCodes
{
    public const string ValidationFailed = "validation_failed";
    public const string Unauthorized = "unauthorized";
    public const string Forbidden = "forbidden";
    public const string NotFound = "not_found";
    public const string Conflict = "conflict";

    // Requests and unexpected failures
    public const string BadRequest = "bad_request";
    public const string MethodNotAllowed = "method_not_allowed";
    public const string UnsupportedMediaType = "unsupported_media_type";
    public const string ConcurrencyConflict = "concurrency_conflict";
    public const string DuplicateValue = "duplicate_value";
    public const string TooManyRequests = "too_many_requests";
    public const string InternalError = "internal_error";

    // Authentication
    public const string InvalidCredentials = "invalid_credentials";
    public const string AccountLocked = "account_locked";
    public const string AccountDisabled = "account_disabled";
    public const string InvalidRefreshToken = "invalid_refresh_token";
    public const string WrongCurrentPassword = "wrong_current_password";
    public const string PasswordUnchanged = "password_unchanged";

    // User management
    public const string UserNameTaken = "user_name_taken";
    public const string EmailTaken = "email_taken";
    public const string OwnerProtected = "owner_protected";
    public const string CannotDeactivateSelf = "cannot_deactivate_self";

    // Roles
    public const string RoleNameTaken = "role_name_taken";
    public const string SystemRoleLocked = "system_role_locked";
    public const string RoleInUse = "role_in_use";

    // Branches
    public const string BranchNameTaken = "branch_name_taken";
    public const string MainBranchProtected = "main_branch_protected";
    public const string BranchHasActiveUsers = "branch_has_active_users";
    public const string BranchHasOpenShift = "branch_has_open_shift";

    // Catalog
    public const string CategoryNameTaken = "category_name_taken";
    public const string CategoryHasChildren = "category_has_children";
    public const string CategoryHasProducts = "category_has_products";
    public const string BrandNameTaken = "brand_name_taken";
    public const string BrandInUse = "brand_in_use";
    public const string VariantAttributeNameTaken = "variant_attribute_name_taken";
    public const string VariantAttributeValueTaken = "variant_attribute_value_taken";
    public const string VariantAlreadyExists = "variant_already_exists";
    public const string ProductHasManyVariants = "product_has_many_variants";
    public const string ProductHasNoOptions = "product_has_no_options";
    public const string SerialTrackingLocked = "serial_tracking_locked";
    public const string ProductCodeTaken = "product_code_taken";
    public const string LockConflict = "lock_conflict";

    // Stock
    public const string InsufficientStock = "insufficient_stock";
    public const string StockFrozen = "stock_frozen_by_count";
    public const string NotEnoughReserved = "not_enough_reserved";
    public const string SerialTracked = "serial_tracked";
    public const string DuplicateSerial = "duplicate_serial";
    public const string UnitNotInStock = "unit_not_in_stock";
    public const string CountAlreadyOpen = "count_already_open";
    public const string CountNotOpen = "count_not_open";
    public const string CountIncomplete = "count_incomplete";
    public const string ReasonRequired = "reason_required";
    public const string StockChangedDuringCount = "stock_changed_during_count";
    public const string CountBelowReserved = "count_below_reserved";
    public const string SerialNotInCount = "serial_not_in_count";

    // Terminals and shifts
    public const string MachineKeyTaken = "machine_key_taken";
    public const string TerminalInactive = "terminal_inactive";
    public const string TerminalHasOpenShift = "terminal_has_open_shift";
    public const string BranchInactive = "branch_inactive";
    public const string ShiftAlreadyOpen = "shift_already_open";
    public const string TerminalBusy = "terminal_busy";
    public const string ShiftAlreadyClosed = "shift_already_closed";
    public const string CloseNoteRequired = "close_note_required";
    public const string UserHasOpenShift = "user_has_open_shift";

    // Print profiles
    public const string PrintProfileNameTaken = "print_profile_name_taken";
    public const string PrintProfileIsDefault = "print_profile_is_default";
    public const string PrintProfileInactive = "print_profile_inactive";
    public const string PrintProfileInUse = "print_profile_in_use";

    // Payment methods
    public const string PaymentMethodNameTaken = "payment_method_name_taken";
    public const string SystemPaymentMethodLocked = "system_payment_method_locked";
    public const string PaymentMethodInactive = "payment_method_inactive";

    // Suppliers
    public const string SupplierNameTaken = "supplier_name_taken";
    public const string SupplierPhoneRequired = "supplier_phone_required";
    public const string SupplierPhoneTaken = "supplier_phone_taken";
    public const string SupplierNationalIdRequired = "supplier_national_id_required";
    public const string SupplierNationalIdInvalid = "supplier_national_id_invalid";
    public const string SupplierNationalIdTaken = "supplier_national_id_taken";
    public const string SupplierNotIndividual = "supplier_not_individual";
    public const string SupplierIdentityImageInvalid = "supplier_identity_image_invalid";
    public const string SupplierIdentityImageTooLarge = "supplier_identity_image_too_large";
    public const string SupplierInUse = "supplier_in_use";
    public const string SupplierInactive = "supplier_inactive";
    public const string SupplierAdjustmentAmountZero = "supplier_adjustment_amount_zero";

    // Purchasing
    public const string PurchaseInvoiceAlreadyCancelled = "purchase_invoice_already_cancelled";
    public const string PurchaseInvoiceHasReturns = "purchase_invoice_has_returns";
    public const string PurchaseInvoiceUnitUnavailable = "purchase_invoice_unit_unavailable";
    public const string PurchasePaidExceedsTotal = "purchase_paid_exceeds_total";
    public const string PaymentMethodRequired = "payment_method_required";
    public const string PurchaseReturnInvoiceCancelled = "purchase_return_invoice_cancelled";
    public const string PurchaseReturnQuantityExceeded = "purchase_return_quantity_exceeded";
    public const string PurchaseReturnUnitUnavailable = "purchase_return_unit_unavailable";
    public const string PurchaseReturnRefundExceedsTotal = "purchase_return_refund_exceeds_total";
    public const string SupplierPaymentAlreadyVoided = "supplier_payment_already_voided";

    // Repeated operations
    public const string IdempotencyKeyRequired = "idempotency_key_required";
    public const string InvalidIdempotencyKey = "invalid_idempotency_key";
    public const string IdempotencyKeyReused = "idempotency_key_reused";

    // Imports
    public const string FileTooLarge = "file_too_large";
    public const string FileNotExcel = "file_not_excel";
    public const string NoSheet = "no_sheet";
    public const string MissingColumns = "missing_columns";
    public const string DuplicateColumns = "duplicate_columns";
    public const string TooManyRows = "too_many_rows";
    public const string ImportAlreadyApplied = "import_already_applied";
    public const string ImportNotPreviewed = "import_not_previewed";
    public const string ImportHasErrors = "import_has_errors";
    public const string ImportHasMissing = "import_has_missing";
    public const string ImportChanged = "import_changed";

    // Labels
    public const string VariantHasNoCode = "variant_has_no_code";

    // Client version
    public const string ClientVersionRequired = "client_version_required";
    public const string InvalidClientVersion = "invalid_client_version";
    public const string ClientUpgradeRequired = "client_upgrade_required";
}