# Backend readiness D1 - runtime authorization inventory

- Baseline: fc85838d02ccc9a42d2f3ed71b66c33eabd54471 (C4 PR #125 merged).
- Existing production authorization and business rules are unchanged. All API routes are inventoried from actual ASP.NET endpoint metadata. Explicit anonymous routes still match the fixed allowlist; public storefront metadata is distinguished from guest/customer ownership, contact receipt capability and proof/grant flows.
- Runtime effective policy verifies authentication scheme, password-change requirement, permission codes and owner requirement. Web-admin routes require staff permissions. Desktop and web staff without privileges are denied at every privileged route; an active opaque customer session cannot enter staff routes.
- Probe paths now satisfy numeric, GUID, print and export-format constraints; both xlsx and pdf are checked.
- The non-API /health endpoint is deliberately anonymous and reports status only. Development documentation and proxy/host behavior remain deployment review items.
- This is route-level evidence, not proof of resource ownership or branch isolation. D2+ will review user/role mutation and object-level isolation, including allowed/denied operations and absence of money/stock side effects.

## Release regression tests

- Architecture: 13/13 passed; 0 failed, 0 skipped.
- Unit: 435/435 passed; 0 failed, 0 skipped.
- Integration: 1154/1154 passed; 0 failed, 0 skipped.

## API route matrix

| Method | Route template | Action | Effective authorization / anonymous reason |
|---|---|---|---|
| DELETE | `api/v1/brands/{id:int}` | `BrandsController.Delete` | Staff: Brands.Delete |
| DELETE | `api/v1/categories/{id:int}` | `CategoriesController.Delete` | Staff: Categories.Delete |
| DELETE | `api/v1/print-profiles/{id:int}/logo` | `PrintProfilesController.RemoveLogo` | Staff: Settings.Update |
| DELETE | `api/v1/print-profiles/{id:int}` | `PrintProfilesController.Delete` | Staff: Settings.Update |
| DELETE | `api/v1/roles/{id:int}` | `RolesController.Delete` | Staff: Users.Manage |
| DELETE | `api/v1/store/cart/items/{id:long}` | `StoreCartController.Remove` | Guest/customer ownership or order-grant/proof flow; D2+ review |
| DELETE | `api/v1/store/me/addresses/{id:long}` | `StoreAddressesController.Remove` | Customer session; object ownership in service |
| DELETE | `api/v1/store/me/favorites/{id:long}` | `StoreFavoritesController.Remove` | Customer session; object ownership in service |
| DELETE | `api/v1/suppliers/{id:int}/identity/back-image` | `SuppliersController.RemoveBackImage` | Staff: Suppliers.Update |
| DELETE | `api/v1/suppliers/{id:int}/identity/front-image` | `SuppliersController.RemoveFrontImage` | Staff: Suppliers.Update |
| DELETE | `api/v1/suppliers/{id:int}` | `SuppliersController.Delete` | Staff: Suppliers.Delete |
| DELETE | `api/v1/terminals/{id:int}/printers/{kind}` | `TerminalsController.RemovePrinter` | Staff: Settings.Update |
| DELETE | `api/v1/web-admin/categories/{id:long}` | `WebCatalogAdminController.DisableCategory` | Staff: WebCategories.Delete |
| DELETE | `api/v1/web-admin/pages/{id:long}` | `WebContentController.DeletePage` | Staff: WebPages.Delete |
| DELETE | `api/v1/web-admin/products/{id:long}` | `WebCatalogAdminController.HideListing` | Staff: WebProducts.Delete |
| DELETE | `api/v1/web-admin/products/{listingId:long}/images/{id:long}` | `WebImagesAdminController.Delete` | Staff: WebProducts.Delete |
| DELETE | `api/v1/web-admin/videos/{id:long}` | `WebContentController.DeleteVideo` | Staff: Videos.Delete |
| GET | `api/v1/activity-logs/{id:long}` | `ActivityLogsController.Get` | Staff: ActivityLogs.View |
| GET | `api/v1/activity-logs` | `ActivityLogsController.List` | Staff: ActivityLogs.View |
| GET | `api/v1/app/info` | `AppController.Info` | Public app compatibility metadata |
| GET | `api/v1/auth/me` | `AuthController.Me` | Staff self-service; temporary password allowed |
| GET | `api/v1/branches/{id:int}` | `BranchesController.Get` | Staff: Settings.View |
| GET | `api/v1/branches` | `BranchesController.List` | Staff: Settings.View |
| GET | `api/v1/brands` | `BrandsController.List` | Staff: Brands.View |
| GET | `api/v1/cashbox/accounts/{id:long}/statement` | `CashboxController.Statement` | Staff: Cashbox.View |
| GET | `api/v1/cashbox/branches/{branchId:int:min(1)}/activation` | `CashboxController.Activation` | Staff: Cashbox.Activate |
| GET | `api/v1/cashbox/drawers` | `CashboxController.Drawers` | Staff: Cashbox.View |
| GET | `api/v1/categories` | `CategoriesController.Tree` | Staff: Categories.View |
| GET | `api/v1/coupons/{id:long}/usage` | `CouponsController.Usage` | Staff: Coupons.View |
| GET | `api/v1/coupons/{id:long}` | `CouponsController.Get` | Staff: Coupons.View |
| GET | `api/v1/coupons` | `CouponsController.List` | Staff: Coupons.View |
| GET | `api/v1/customer-payments/{id:long}` | `CustomerPaymentsController.Get` | Staff: CustomerPayments.View |
| GET | `api/v1/customers/{id:int}/invoices` | `CustomersController.Invoices` | Staff: Customers.View |
| GET | `api/v1/customers/{id:int}/statement` | `CustomersController.Statement` | Staff: Customers.ViewStatement |
| GET | `api/v1/customers/{id:int}` | `CustomersController.Get` | Staff: Customers.View |
| GET | `api/v1/customers` | `CustomersController.List` | Staff: Customers.View |
| GET | `api/v1/employees/{id:int}/advances` | `EmployeesController.ListAdvances` | Staff: Payroll.View |
| GET | `api/v1/employees/{id:int}/salary-terms` | `EmployeesController.Terms` | Staff: Payroll.View |
| GET | `api/v1/employees/{id:int}/statement` | `EmployeesController.Statement` | Staff: Payroll.View |
| GET | `api/v1/employees` | `EmployeesController.List` | Staff: Employees.View |
| GET | `api/v1/exchanges/{id:long}` | `ExchangesController.Get` | Staff: SalesReturns.View |
| GET | `api/v1/expense-categories` | `ExpenseCategoriesController.List` | Staff: Expenses.View |
| GET | `api/v1/expenses` | `ExpensesController.List` | Staff: Expenses.View |
| GET | `api/v1/governorates` | `GovernoratesController.List` | Staff: ShippingCompanies.View |
| GET | `api/v1/imports/template` | `ImportsController.Template` | Staff: Imports.Run |
| GET | `api/v1/imports/{id:long}` | `ImportsController.Get` | Staff: Imports.Run |
| GET | `api/v1/imports` | `ImportsController.List` | Staff: Imports.Run |
| GET | `api/v1/offers/variants` | `OffersController.Variants` | Staff: Offers.View |
| GET | `api/v1/offers/{id:long}` | `OffersController.Get` | Staff: Offers.View |
| GET | `api/v1/offers` | `OffersController.List` | Staff: Offers.View |
| GET | `api/v1/payment-methods` | `PaymentMethodsController.List` | Staff: PaymentMethods.View |
| GET | `api/v1/payroll/preview` | `PayrollController.Preview` | Staff: Payroll.View |
| GET | `api/v1/payroll/{id:long}` | `PayrollController.Find` | Staff: Payroll.View |
| GET | `api/v1/permissions` | `PermissionsController.List` | Staff: Users.Manage |
| GET | `api/v1/print-profiles/{id:int}/logo` | `PrintProfilesController.GetLogo` | Staff: Settings.View |
| GET | `api/v1/print-profiles/{id:int}` | `PrintProfilesController.Get` | Staff: Settings.View |
| GET | `api/v1/print-profiles` | `PrintProfilesController.List` | Staff: Settings.View |
| GET | `api/v1/product-discounts/active` | `ProductDiscountsController.Active` | Staff: ProductDiscounts.View |
| GET | `api/v1/product-discounts/variants` | `ProductDiscountsController.Variants` | Staff: ProductDiscounts.View |
| GET | `api/v1/product-discounts/{id:long}` | `ProductDiscountsController.Get` | Staff: ProductDiscounts.View |
| GET | `api/v1/product-discounts` | `ProductDiscountsController.List` | Staff: ProductDiscounts.View |
| GET | `api/v1/products/{id:int}` | `ProductsController.Get` | Staff: Products.View |
| GET | `api/v1/products` | `ProductsController.List` | Staff: Products.View |
| GET | `api/v1/purchase-invoices/{id:long}` | `PurchaseInvoicesController.Get` | Staff: Purchases.View |
| GET | `api/v1/purchase-invoices` | `PurchaseInvoicesController.List` | Staff: Purchases.View |
| GET | `api/v1/purchase-returns/{id:long}` | `PurchaseReturnsController.Get` | Staff: PurchaseReturns.View |
| GET | `api/v1/purchase-returns` | `PurchaseReturnsController.List` | Staff: PurchaseReturns.View |
| GET | `api/v1/reports/finance/balances/export/{format:regex(^(xlsx\|pdf)$)}` | `FinanceReportsController.Balances` | Staff: Reports.Finance |
| GET | `api/v1/reports/finance/balances/{format:regex(^print$)}` | `FinanceReportsController.Balances` | Staff: Reports.Finance |
| GET | `api/v1/reports/finance/balances` | `FinanceReportsController.Balances` | Staff: Reports.Finance |
| GET | `api/v1/reports/finance/cutover-history/export/{format:regex(^(xlsx\|pdf)$)}` | `FinanceReportsController.CutoverHistory` | Staff: Reports.Finance |
| GET | `api/v1/reports/finance/cutover-history/{format:regex(^print$)}` | `FinanceReportsController.CutoverHistory` | Staff: Reports.Finance |
| GET | `api/v1/reports/finance/cutover-history` | `FinanceReportsController.CutoverHistory` | Staff: Reports.Finance |
| GET | `api/v1/reports/finance/employees/export/{format:regex(^(xlsx\|pdf)$)}` | `FinanceReportsController.Employees` | Staff: Payroll.View, Reports.Employees |
| GET | `api/v1/reports/finance/employees/{format:regex(^print$)}` | `FinanceReportsController.Employees` | Staff: Payroll.View, Reports.Employees |
| GET | `api/v1/reports/finance/employees` | `FinanceReportsController.Employees` | Staff: Payroll.View, Reports.Employees |
| GET | `api/v1/reports/finance/inventory/export/{format:regex(^(xlsx\|pdf)$)}` | `FinanceReportsController.Inventory` | Staff: Reports.Finance, Reports.ViewProfit |
| GET | `api/v1/reports/finance/inventory/{format:regex(^print$)}` | `FinanceReportsController.Inventory` | Staff: Reports.Finance, Reports.ViewProfit |
| GET | `api/v1/reports/finance/inventory` | `FinanceReportsController.Inventory` | Staff: Reports.Finance, Reports.ViewProfit |
| GET | `api/v1/reports/finance/movements/export/{format:regex(^(xlsx\|pdf)$)}` | `FinanceReportsController.Movements` | Staff: Reports.Finance |
| GET | `api/v1/reports/finance/movements/{format:regex(^print$)}` | `FinanceReportsController.Movements` | Staff: Reports.Finance |
| GET | `api/v1/reports/finance/movements` | `FinanceReportsController.Movements` | Staff: Reports.Finance |
| GET | `api/v1/reports/finance/profit/export/{format:regex(^(xlsx\|pdf)$)}` | `FinanceReportsController.Profit` | Staff: Reports.Finance, Reports.ViewProfit |
| GET | `api/v1/reports/finance/profit/{format:regex(^print$)}` | `FinanceReportsController.Profit` | Staff: Reports.Finance, Reports.ViewProfit |
| GET | `api/v1/reports/finance/profit` | `FinanceReportsController.Profit` | Staff: Reports.Finance, Reports.ViewProfit |
| GET | `api/v1/reports/promotions/export/{format:regex(^(xlsx\|pdf)$)}` | `PromotionReportsController.Get` | Staff: Reports.Promotions |
| GET | `api/v1/reports/promotions/{format:regex(^print$)}` | `PromotionReportsController.Get` | Staff: Reports.Promotions |
| GET | `api/v1/reports/promotions` | `PromotionReportsController.Get` | Staff: Reports.Promotions |
| GET | `api/v1/reports/service-providers/export/{format:regex(^(xlsx\|pdf)$)}` | `ServiceProviderReportsController.Get` | Staff: Reports.ServiceProviders |
| GET | `api/v1/reports/service-providers/{format:regex(^print$)}` | `ServiceProviderReportsController.Get` | Staff: Reports.ServiceProviders |
| GET | `api/v1/reports/service-providers` | `ServiceProviderReportsController.Get` | Staff: Reports.ServiceProviders |
| GET | `api/v1/reports/shipping/export/{format:regex(^(xlsx\|pdf)$)}` | `ShippingReportsController.Get` | Staff: Reports.Shipping |
| GET | `api/v1/reports/shipping/{format:regex(^print$)}` | `ShippingReportsController.Get` | Staff: Reports.Shipping |
| GET | `api/v1/reports/shipping` | `ShippingReportsController.Get` | Staff: Reports.Shipping |
| GET | `api/v1/roles/{id:int}` | `RolesController.Get` | Staff: Users.Manage |
| GET | `api/v1/roles` | `RolesController.List` | Staff: Users.Manage |
| GET | `api/v1/sale-invoices/export/pdf` | `SaleInvoicesController.ExportPdf` | Staff: Invoices.Export, Invoices.View |
| GET | `api/v1/sale-invoices/export/xlsx` | `SaleInvoicesController.ExportExcel` | Staff: Invoices.Export, Invoices.View |
| GET | `api/v1/sale-invoices/items/lookup` | `SaleInvoicesController.Lookup` | Staff: Sales.Create |
| GET | `api/v1/sale-invoices/items` | `SaleInvoicesController.Items` | Staff: Sales.Create |
| GET | `api/v1/sale-invoices/{id:long}/receipt/pdf` | `SaleInvoicesController.ReceiptPdf` | Staff: Invoices.Export, Invoices.View |
| GET | `api/v1/sale-invoices/{id:long}/receipt` | `SaleInvoicesController.Receipt` | Staff: Invoices.Print |
| GET | `api/v1/sale-invoices/{id:long}/warranty/print` | `SaleInvoicesController.PrintWarranty` | Staff: Warranties.Print |
| GET | `api/v1/sale-invoices/{id:long}/warranty` | `SaleInvoicesController.Warranty` | Staff: Warranties.View |
| GET | `api/v1/sale-invoices/{id:long}` | `SaleInvoicesController.Get` | Staff: Invoices.View |
| GET | `api/v1/sale-invoices` | `SaleInvoicesController.List` | Staff: Invoices.View |
| GET | `api/v1/sale-movement` | `SaleMovementController.Get` | Staff: Products.ViewCost, Reports.View, Reports.ViewProfit |
| GET | `api/v1/sale-returns/{id:long}` | `SaleReturnsController.Get` | Staff: SalesReturns.View |
| GET | `api/v1/serial-units/lookup` | `SerialUnitsController.Lookup` | Staff: SerialUnits.View |
| GET | `api/v1/serial-units/{id:long}` | `SerialUnitsController.Get` | Staff: SerialUnits.View |
| GET | `api/v1/serial-units` | `SerialUnitsController.List` | Staff: SerialUnits.View |
| GET | `api/v1/service-machines/{id:long}/days/{date}` | `ServiceMachinesController.PreviewDay` | Staff: ServiceProviders.View |
| GET | `api/v1/service-machines/{id:long}/top-ups` | `ServiceMachinesController.ListTopUps` | Staff: ServiceProviders.View |
| GET | `api/v1/service-machines/{id:long}` | `ServiceMachinesController.GetMachine` | Staff: ServiceProviders.View |
| GET | `api/v1/service-providers/{id:long}/machines` | `ServiceProvidersController.Machines` | Staff: ServiceProviders.View |
| GET | `api/v1/service-providers/{id:long}` | `ServiceProvidersController.GetCompany` | Staff: ServiceProviders.View |
| GET | `api/v1/service-providers` | `ServiceProvidersController.List` | Staff: ServiceProviders.View |
| GET | `api/v1/settings` | `SettingsController.Get` | Staff: Settings.View |
| GET | `api/v1/shifts/current` | `ShiftsController.Current` | Staff: Shifts.Open |
| GET | `api/v1/shifts/{id:long}` | `ShiftsController.Get` | Staff: Shifts.View |
| GET | `api/v1/shifts` | `ShiftsController.List` | Staff: Shifts.View |
| GET | `api/v1/shipping-companies/{id:int}/statement/export/{format:regex(^(xlsx\|pdf)$)}` | `ShippingCompaniesController.ExportStatement` | Staff: CarrierStatements.Export, CarrierStatements.View |
| GET | `api/v1/shipping-companies/{id:int}/statement/print` | `ShippingCompaniesController.PrintStatement` | Staff: CarrierStatements.View, Reports.Print |
| GET | `api/v1/shipping-companies/{id:int}/statement` | `ShippingCompaniesController.Statement` | Staff: CarrierStatements.View |
| GET | `api/v1/shipping-companies/{id:int}` | `ShippingCompaniesController.GetShippingCompany` | Staff: ShippingCompanies.View |
| GET | `api/v1/shipping-companies` | `ShippingCompaniesController.List` | Staff: ShippingCompanies.View |
| GET | `api/v1/shipping-orders/{id:long}/return-inspection` | `ShippingOrdersController.ReturnInspection` | Staff: ShippingOrders.View |
| GET | `api/v1/shipping-orders/{id:long}` | `ShippingOrdersController.Detail` | Staff: ShippingOrders.View |
| GET | `api/v1/shipping-orders` | `ShippingOrdersController.List` | Staff: ShippingOrders.View |
| GET | `api/v1/shipping-rates/{id:long}` | `ShippingRatesController.GetShippingRate` | Staff: ShippingRates.View |
| GET | `api/v1/shipping-rates` | `ShippingRatesController.List` | Staff: ShippingRates.View |
| GET | `api/v1/stock-counts/{id:int}` | `StockCountsController.Get` | Staff: Stocktake.View |
| GET | `api/v1/stock-counts` | `StockCountsController.List` | Staff: Stocktake.View |
| GET | `api/v1/stock/low` | `StockController.Low` | Staff: Stock.View |
| GET | `api/v1/stock/movements/summary` | `StockController.Summary` | Staff: Stock.View |
| GET | `api/v1/stock/movements` | `StockController.Movements` | Staff: Stock.View |
| GET | `api/v1/stock` | `StockController.List` | Staff: Stock.View |
| GET | `api/v1/store/cart/merge` | `StoreCartController.PreviewMerge` | Customer session; object ownership in service |
| GET | `api/v1/store/cart/suggestions` | `StoreCartController.Suggestions` | Guest/customer ownership or order-grant/proof flow; D2+ review |
| GET | `api/v1/store/cart` | `StoreCartController.Get` | Guest/customer ownership or order-grant/proof flow; D2+ review |
| GET | `api/v1/store/categories` | `StoreCatalogController.Categories` | Public published storefront content or contact submission |
| GET | `api/v1/store/contact/{id:guid}` | `WebContentController.ContactStatus` | Contact receipt capability; D2+ review |
| GET | `api/v1/store/contact` | `WebContentController.ContactOptions` | Public published storefront content or contact submission |
| GET | `api/v1/store/images/{id:long}` | `StoreImagesController.Get` | Public published storefront content or contact submission |
| GET | `api/v1/store/me/addresses` | `StoreAddressesController.Get` | Customer session; object ownership in service |
| GET | `api/v1/store/me/coupons` | `StoreCartController.Coupons` | Customer session; object ownership in service |
| GET | `api/v1/store/me/favorites` | `StoreFavoritesController.Get` | Customer session; object ownership in service |
| GET | `api/v1/store/orders/{id:guid}/payment-proofs` | `StoreCartController.ListProofs` | Guest/customer ownership or order-grant/proof flow; D2+ review |
| GET | `api/v1/store/orders/{id:guid}/payment-wallets` | `StoreCartController.ListPaymentWallets` | Guest/customer ownership or order-grant/proof flow; D2+ review |
| GET | `api/v1/store/orders/{id:guid}/review-products` | `StoreCartController.ReviewProducts` | Guest/customer ownership or order-grant/proof flow; D2+ review |
| GET | `api/v1/store/orders/{id:guid}/tracking` | `WebReviewController.Tracking` | Guest/customer ownership or order-grant/proof flow; D2+ review |
| GET | `api/v1/store/orders/{id:guid}` | `StoreCartController.GetOrder` | Guest/customer ownership or order-grant/proof flow; D2+ review |
| GET | `api/v1/store/pages/{slug}` | `WebContentController.Page` | Public published storefront content or contact submission |
| GET | `api/v1/store/pages` | `WebContentController.Pages` | Public published storefront content or contact submission |
| GET | `api/v1/store/products/{listingId:long}/images` | `StoreImagesController.List` | Public published storefront content or contact submission |
| GET | `api/v1/store/products/{slug}/reviews` | `WebReviewController.ProductReviews` | Public published storefront content or contact submission |
| GET | `api/v1/store/products/{slug}` | `StoreCatalogController.Product` | Public published storefront content or contact submission |
| GET | `api/v1/store/products` | `StoreCatalogController.Products` | Public published storefront content or contact submission |
| GET | `api/v1/store/reviews` | `WebReviewController.StoreReviews` | Public published storefront content or contact submission |
| GET | `api/v1/store/suggestions` | `StoreCatalogController.Suggestions` | Public published storefront content or contact submission |
| GET | `api/v1/store/videos` | `WebContentController.Videos` | Public published storefront content or contact submission |
| GET | `api/v1/supplier-accounts/{supplierId:int}/statement` | `SupplierAccountsController.Statement` | Staff: SupplierAccounts.View |
| GET | `api/v1/supplier-payments/{id:long}` | `SupplierPaymentsController.Get` | Staff: SupplierPayments.View |
| GET | `api/v1/supplier-payments` | `SupplierPaymentsController.List` | Staff: SupplierPayments.View |
| GET | `api/v1/supplier-reports/balances` | `SupplierReportsController.Balances` | Staff: Reports.Suppliers |
| GET | `api/v1/supplier-reports/purchases` | `SupplierReportsController.Purchases` | Staff: Reports.Suppliers |
| GET | `api/v1/suppliers/{id:int}/identity/back-image` | `SuppliersController.GetBackImage` | Staff: Suppliers.ViewIdentity |
| GET | `api/v1/suppliers/{id:int}/identity/front-image` | `SuppliersController.GetFrontImage` | Staff: Suppliers.ViewIdentity |
| GET | `api/v1/suppliers/{id:int}/identity` | `SuppliersController.GetIdentity` | Staff: Suppliers.ViewIdentity |
| GET | `api/v1/suppliers/{id:int}` | `SuppliersController.Get` | Staff: Suppliers.View |
| GET | `api/v1/suppliers` | `SuppliersController.List` | Staff: Suppliers.View |
| GET | `api/v1/terminals/current` | `TerminalsController.Current` | Staff: Shifts.Open |
| GET | `api/v1/terminals/{id:int}/print-config` | `TerminalsController.PrintConfig` | Staff: Printing.Use |
| GET | `api/v1/terminals/{id:int}/printers` | `TerminalsController.Printers` | Staff: Settings.View |
| GET | `api/v1/terminals` | `TerminalsController.List` | Staff: Terminals.View |
| GET | `api/v1/users/{id:int}` | `UsersController.Get` | Staff: Users.Manage |
| GET | `api/v1/users` | `UsersController.List` | Staff: Users.Manage |
| GET | `api/v1/variant-attributes` | `VariantAttributesController.List` | Staff: VariantAttributes.View |
| GET | `api/v1/variants/lookup` | `VariantsController.Lookup` | Staff: Products.View |
| GET | `api/v1/variants/search` | `VariantsController.Search` | Staff: Products.View |
| GET | `api/v1/variants/{id:int}/label-data` | `VariantsController.LabelData` | Staff: Products.Print |
| GET | `api/v1/wallets` | `WalletsController.List` | Staff: Cashbox.View |
| GET | `api/v1/web-admin/categories` | `WebCatalogAdminController.Categories` | Staff: WebCategories.View |
| GET | `api/v1/web-admin/contact` | `WebContentController.ContactList` | Staff: WebContact.View |
| GET | `api/v1/web-admin/dashboard` | `WebDashboardController.Get` | Staff: WebDashboard.View |
| GET | `api/v1/web-admin/images/{id:long}` | `WebImagesAdminController.Get` | Staff: WebProducts.View |
| GET | `api/v1/web-admin/orders/{id:long}/fulfillment-lines/{priceLineId:long}/units` | `WebOrderAdminController.UnitOptions` | Staff: WebOrders.Approve |
| GET | `api/v1/web-admin/orders/{id:long}/fulfillment-lines` | `WebOrderAdminController.FulfillmentLines` | Staff: WebOrders.View |
| GET | `api/v1/web-admin/orders/{id:long}/returns` | `WebOrderAdminController.Returns` | Staff: WebReturns.View |
| GET | `api/v1/web-admin/orders` | `WebOrderAdminController.List` | Staff: WebOrders.View |
| GET | `api/v1/web-admin/pages` | `WebContentController.AdminPages` | Staff: WebPages.View |
| GET | `api/v1/web-admin/products/candidates` | `WebCatalogAdminController.Candidates` | Staff: WebProducts.View |
| GET | `api/v1/web-admin/products/{listingId:long}/images` | `WebImagesAdminController.List` | Staff: WebProducts.View |
| GET | `api/v1/web-admin/products` | `WebCatalogAdminController.Products` | Staff: WebProducts.View |
| GET | `api/v1/web-admin/proofs/{id:long}/image` | `WebPaymentProofAdminController.Image` | Staff: WebPaymentProofs.View |
| GET | `api/v1/web-admin/proofs` | `WebPaymentProofAdminController.List` | Staff: WebPaymentProofs.View |
| GET | `api/v1/web-admin/refunds/{id:long}/payments` | `WebRefundAdminController.Payments` | Staff: WebRefunds.View |
| GET | `api/v1/web-admin/refunds` | `WebPaymentProofAdminController.Refunds` | Staff: WebPaymentProofs.View |
| GET | `api/v1/web-admin/refusal-balances/{id:long}` | `WebRefundAdminController.Refusal` | Staff: WebRefunds.View |
| GET | `api/v1/web-admin/reports/movement` | `WebReportController.Movement` | Staff: WebReports.View |
| GET | `api/v1/web-admin/reports/returns` | `WebReportController.Returns` | Staff: WebReports.View |
| GET | `api/v1/web-admin/reports/summary` | `WebReportController.Summary` | Staff: WebReports.View |
| GET | `api/v1/web-admin/reviews` | `WebReviewController.ReviewList` | Staff: Reviews.View |
| GET | `api/v1/web-admin/settings/branches/{branchId:int}/contact` | `WebStoreSettingsController.GetContact` | Owner + Staff: Settings.View |
| GET | `api/v1/web-admin/settings/branches/{branchId:int}/delivery-routes` | `WebStoreSettingsController.ListRoutes` | Owner + Staff: Settings.View |
| GET | `api/v1/web-admin/settings/branches/{branchId:int}` | `WebStoreSettingsController.Get` | Owner + Staff: Settings.View |
| GET | `api/v1/web-admin/staff/permissions` | `WebStaffController.PermissionCatalog` | Owner + Staff: Users.Manage |
| GET | `api/v1/web-admin/staff/{id:int}` | `WebStaffController.Get` | Owner + Staff: Users.Manage |
| GET | `api/v1/web-admin/staff` | `WebStaffController.List` | Owner + Staff: Users.Manage |
| GET | `api/v1/web-admin/videos` | `WebContentController.AdminVideos` | Staff: Videos.View |
| GET | `api/v1/web-discounts/active` | `WebDiscountsController.Active` | Staff: WebDiscounts.View |
| GET | `api/v1/web-discounts/variants` | `WebDiscountsController.Variants` | Staff: WebDiscounts.View |
| GET | `api/v1/web-discounts/{id:long}` | `WebDiscountsController.Get` | Staff: WebDiscounts.View |
| GET | `api/v1/web-discounts` | `WebDiscountsController.List` | Staff: WebDiscounts.View |
| POST | `api/v1/auth/change-password` | `AuthController.ChangePassword` | Staff self-service; temporary password allowed |
| POST | `api/v1/auth/login` | `AuthController.Login` | Authentication bootstrap / credential or proof flow |
| POST | `api/v1/auth/logout` | `AuthController.Logout` | Authentication bootstrap / credential or proof flow |
| POST | `api/v1/auth/refresh` | `AuthController.Refresh` | Authentication bootstrap / credential or proof flow |
| POST | `api/v1/branches` | `BranchesController.Create` | Staff: Settings.Update |
| POST | `api/v1/brands` | `BrandsController.Create` | Staff: Brands.Create |
| POST | `api/v1/cashbox/deposits` | `CashboxController.Deposit` | Staff: Cashbox.Create |
| POST | `api/v1/cashbox/transactions/{id:long}/fee-refund` | `CashboxController.RefundFee` | Staff: Cashbox.Reverse |
| POST | `api/v1/cashbox/transactions/{id:long}/reverse` | `CashboxController.Reverse` | Staff: Cashbox.Reverse |
| POST | `api/v1/cashbox/transfers` | `CashboxController.Transfer` | Staff: Cashbox.Transfer |
| POST | `api/v1/cashbox/withdrawals` | `CashboxController.Withdraw` | Staff: Cashbox.Create |
| POST | `api/v1/categories` | `CategoriesController.Create` | Staff: Categories.Create |
| POST | `api/v1/codes/{id:int}/deactivate` | `CodesController.Deactivate` | Staff: Products.Update |
| POST | `api/v1/coupons/{id:long}/distributions` | `CouponsController.Distribute` | Staff: Coupons.Distribute |
| POST | `api/v1/coupons/{id:long}/publish` | `CouponsController.Publish` | Staff: Coupons.Approve |
| POST | `api/v1/coupons/{id:long}/stop` | `CouponsController.Stop` | Staff: Coupons.Approve |
| POST | `api/v1/coupons` | `CouponsController.Create` | Staff: Coupons.Create |
| POST | `api/v1/customer-payments/refund` | `CustomerPaymentsController.Refund` | Staff: CustomerPayments.Refund |
| POST | `api/v1/customer-payments/{id:long}/void` | `CustomerPaymentsController.Void` | Staff: CustomerPayments.Void |
| POST | `api/v1/customer-payments` | `CustomerPaymentsController.Collect` | Staff: CustomerPayments.Create |
| POST | `api/v1/customers` | `CustomersController.Create` | Staff: Customers.Create |
| POST | `api/v1/employees/{id:int}/advances/{advanceId:long}/reverse` | `EmployeesController.ReverseAdvance` | Staff: Employees.ReverseAdvance |
| POST | `api/v1/employees/{id:int}/advances` | `EmployeesController.CreateAdvance` | Staff: Employees.Advance |
| POST | `api/v1/employees/{id:int}/salary-terms` | `EmployeesController.AddTerms` | Staff: Employees.ManageSalary |
| POST | `api/v1/employees` | `EmployeesController.Create` | Staff: Employees.Create |
| POST | `api/v1/exchanges` | `ExchangesController.Create` | Staff: Sales.Create, SalesReturns.Create |
| POST | `api/v1/expense-categories` | `ExpenseCategoriesController.Create` | Staff: Expenses.ManageCategories |
| POST | `api/v1/expenses/{id:long}/reverse` | `ExpensesController.Reverse` | Staff: Expenses.Reverse |
| POST | `api/v1/expenses` | `ExpensesController.Create` | Staff: Expenses.Create |
| POST | `api/v1/imports/preview` | `ImportsController.Preview` | Staff: Imports.Run |
| POST | `api/v1/imports/{id:long}/apply` | `ImportsController.Apply` | Staff: Imports.Run |
| POST | `api/v1/offers/active` | `OffersController.Active` | Staff: Offers.View |
| POST | `api/v1/offers/{id:long}/preview` | `OffersController.Preview` | Staff: Offers.View |
| POST | `api/v1/offers/{id:long}/publish` | `OffersController.Publish` | Staff: Offers.Approve |
| POST | `api/v1/offers/{id:long}/stop` | `OffersController.Stop` | Staff: Offers.Approve |
| POST | `api/v1/offers` | `OffersController.Create` | Staff: Offers.Create |
| POST | `api/v1/payment-methods` | `PaymentMethodsController.Create` | Staff: PaymentMethods.Create |
| POST | `api/v1/payroll/{id:long}/payments/{paymentId:long}/reverse` | `PayrollController.ReversePayment` | Staff: Payroll.ReversePayment |
| POST | `api/v1/payroll/{id:long}/payments` | `PayrollController.Pay` | Staff: Payroll.Pay |
| POST | `api/v1/payroll` | `PayrollController.Approve` | Staff: Payroll.Approve |
| POST | `api/v1/print-profiles/{id:int}/set-default` | `PrintProfilesController.SetDefault` | Staff: Settings.Update |
| POST | `api/v1/print-profiles` | `PrintProfilesController.Create` | Staff: Settings.Update |
| POST | `api/v1/product-discounts/{id:long}/preview` | `ProductDiscountsController.Preview` | Staff: ProductDiscounts.View |
| POST | `api/v1/product-discounts/{id:long}/publish` | `ProductDiscountsController.Publish` | Staff: ProductDiscounts.Approve |
| POST | `api/v1/product-discounts/{id:long}/stop` | `ProductDiscountsController.Stop` | Staff: ProductDiscounts.Approve |
| POST | `api/v1/product-discounts` | `ProductDiscountsController.Create` | Staff: ProductDiscounts.Create |
| POST | `api/v1/products/{id:int}/variants` | `ProductsController.CreateVariant` | Staff: Products.Create |
| POST | `api/v1/products` | `ProductsController.Create` | Staff: Products.Create |
| POST | `api/v1/purchase-invoices/{id:long}/cancel` | `PurchaseInvoicesController.Cancel` | Staff: Purchases.Cancel |
| POST | `api/v1/purchase-invoices` | `PurchaseInvoicesController.Create` | Staff: Purchases.Create |
| POST | `api/v1/purchase-returns` | `PurchaseReturnsController.Create` | Staff: PurchaseReturns.Create |
| POST | `api/v1/roles` | `RolesController.Create` | Staff: Users.Manage |
| POST | `api/v1/sale-invoices/preview` | `SaleInvoicesController.Preview` | Staff: Sales.Create |
| POST | `api/v1/sale-invoices/{id:long}/cancel` | `SaleInvoicesController.Cancel` | Staff: Invoices.CancelApproved |
| POST | `api/v1/sale-invoices` | `SaleInvoicesController.Create` | Staff: Sales.Create |
| POST | `api/v1/sale-returns` | `SaleReturnsController.Create` | Staff: SalesReturns.Create |
| POST | `api/v1/serial-units/{id:long}/move` | `SerialUnitsController.Move` | Staff: Stock.Transfer |
| POST | `api/v1/serial-units` | `SerialUnitsController.Register` | Staff: SerialUnits.Manage |
| POST | `api/v1/service-machines/{id:long}/days/{date}/close` | `ServiceMachinesController.CloseDay` | Staff: ServiceProviders.CloseDay |
| POST | `api/v1/service-machines/{id:long}/days/{date}/corrections` | `ServiceMachinesController.CorrectDay` | Staff: ServiceProviders.Correct |
| POST | `api/v1/service-machines/{id:long}/opening-balance/correct` | `ServiceMachinesController.CorrectOpening` | Staff: ServiceProviders.Correct |
| POST | `api/v1/service-machines/{id:long}/retire` | `ServiceMachinesController.Retire` | Staff: ServiceProviders.Delete |
| POST | `api/v1/service-machines/{id:long}/top-ups/{topUpId:long}/reverse` | `ServiceMachinesController.ReverseTopUp` | Staff: ServiceProviders.Correct |
| POST | `api/v1/service-machines/{id:long}/top-ups` | `ServiceMachinesController.RecordTopUp` | Staff: ServiceProviders.TopUp |
| POST | `api/v1/service-providers/{id:long}/disable` | `ServiceProvidersController.Disable` | Staff: ServiceProviders.Delete |
| POST | `api/v1/service-providers/{id:long}/machines` | `ServiceProvidersController.RegisterMachine` | Staff: ServiceProviders.Create |
| POST | `api/v1/service-providers` | `ServiceProvidersController.Create` | Staff: ServiceProviders.Create |
| POST | `api/v1/shifts/open` | `ShiftsController.Open` | Staff: Shifts.Open |
| POST | `api/v1/shifts/{id:long}/close` | `ShiftsController.Close` | Staff: Shifts.Close |
| POST | `api/v1/shipping-companies` | `ShippingCompaniesController.Create` | Staff: ShippingCompanies.Create |
| POST | `api/v1/shipping-orders/{id:long}/assign-refusal-loss` | `ShippingOrdersController.AssignRefusalLoss` | Staff: ShippingOrders.AssignRefusalLoss |
| POST | `api/v1/shipping-orders/{id:long}/cancel-web` | `ShippingOrdersController.CancelWeb` | Staff: ShippingOrders.Approve, WebOrders.Approve |
| POST | `api/v1/shipping-orders/{id:long}/cancel` | `ShippingOrdersController.Cancel` | Staff: Invoices.CancelApproved, ShippingOrders.Approve |
| POST | `api/v1/shipping-orders/{id:long}/confirm-refusal-costs` | `ShippingOrdersController.ConfirmRefusalCosts` | Staff: ShippingOrders.Approve |
| POST | `api/v1/shipping-orders/{id:long}/confirm-return` | `ShippingOrdersController.ConfirmReturn` | Staff: SalesReturns.Create, ShippingOrders.Approve |
| POST | `api/v1/shipping-orders/{id:long}/confirm-web-return` | `ShippingOrdersController.ConfirmWebReturn` | Staff: ShippingOrders.Approve, WebOrders.Approve |
| POST | `api/v1/shipping-orders/{id:long}/correct-before-dispatch` | `ShippingOrdersController.CorrectBeforeDispatch` | Staff: Invoices.CancelApproved, SalesReturns.Create, ShippingOrders.Approve |
| POST | `api/v1/shipping-orders/{id:long}/deliver` | `ShippingOrdersController.Deliver` | Staff: ShippingOrders.ConfirmCollection |
| POST | `api/v1/shipping-orders/{id:long}/dispatch` | `ShippingOrdersController.Dispatch` | Staff: ShippingOrders.Update |
| POST | `api/v1/shipping-orders/{id:long}/inspect-return` | `ShippingOrdersController.InspectReturn` | Staff: ShippingOrders.Approve |
| POST | `api/v1/shipping-orders/{id:long}/receive-return` | `ShippingOrdersController.ReceiveReturn` | Staff: ShippingOrders.Approve |
| POST | `api/v1/shipping-orders/{id:long}/refuse` | `ShippingOrdersController.Refuse` | Staff: ShippingOrders.Approve |
| POST | `api/v1/shipping-orders/{id:long}/return-after-delivery` | `ShippingOrdersController.ReturnAfterDelivery` | Staff: SalesReturns.Create, ShippingOrders.Approve |
| POST | `api/v1/shipping-rates/quote` | `ShippingRatesController.Quote` | Staff: Sales.Create |
| POST | `api/v1/shipping-rates/{id:long}/stop` | `ShippingRatesController.Stop` | Staff: ShippingRates.Update |
| POST | `api/v1/shipping-rates` | `ShippingRatesController.Publish` | Staff: ShippingRates.Update |
| POST | `api/v1/shipping-settlements/preview` | `ShippingSettlementsController.Preview` | Staff: CarrierSettlements.Create |
| POST | `api/v1/shipping-settlements/{id:long}/reverse` | `ShippingSettlementsController.Reverse` | Staff: CarrierSettlements.Reverse |
| POST | `api/v1/shipping-settlements` | `ShippingSettlementsController.Post` | Staff: CarrierSettlements.Create |
| POST | `api/v1/stock-counts/{id:int}/cancel` | `StockCountsController.Cancel` | Staff: Stocktake.Create |
| POST | `api/v1/stock-counts/{id:int}/post` | `StockCountsController.Post` | Staff: Stocktake.Approve |
| POST | `api/v1/stock-counts` | `StockCountsController.Start` | Staff: Stocktake.Create |
| POST | `api/v1/stock/adjust` | `StockController.Adjust` | Staff: Stock.Adjust |
| POST | `api/v1/stock/transfer` | `StockController.Transfer` | Staff: Stock.Transfer |
| POST | `api/v1/store/auth/forgot-password` | `StoreAuthController.ForgotPassword` | Authentication bootstrap / credential or proof flow |
| POST | `api/v1/store/auth/google` | `StoreAuthController.Google` | Authentication bootstrap / credential or proof flow |
| POST | `api/v1/store/auth/link-google` | `StoreAuthController.LinkGoogle` | Customer session; object ownership in service |
| POST | `api/v1/store/auth/login` | `StoreAuthController.Login` | Authentication bootstrap / credential or proof flow |
| POST | `api/v1/store/auth/logout` | `StoreAuthController.Logout` | Authentication bootstrap / credential or proof flow |
| POST | `api/v1/store/auth/refresh` | `StoreAuthController.Refresh` | Authentication bootstrap / credential or proof flow |
| POST | `api/v1/store/auth/register` | `StoreAuthController.Register` | Authentication bootstrap / credential or proof flow |
| POST | `api/v1/store/auth/reset-password` | `StoreAuthController.ResetPassword` | Authentication bootstrap / credential or proof flow |
| POST | `api/v1/store/auth/signup-proof` | `StoreAuthController.SignupProof` | Authentication bootstrap / credential or proof flow |
| POST | `api/v1/store/cart/merge` | `StoreCartController.Merge` | Customer session; object ownership in service |
| POST | `api/v1/store/checkout/quote/{id:guid}/validate` | `StoreCartController.ValidateQuote` | Guest/customer ownership or order-grant/proof flow; D2+ review |
| POST | `api/v1/store/checkout/quote` | `StoreCartController.Quote` | Guest/customer ownership or order-grant/proof flow; D2+ review |
| POST | `api/v1/store/contact` | `WebContentController.SendContact` | Public published storefront content or contact submission |
| POST | `api/v1/store/me/addresses` | `StoreAddressesController.Create` | Customer session; object ownership in service |
| POST | `api/v1/store/me/favorites` | `StoreFavoritesController.Add` | Customer session; object ownership in service |
| POST | `api/v1/store/orders/{id:guid}/accept-quote` | `StoreCartController.AcceptQuote` | Guest/customer ownership or order-grant/proof flow; D2+ review |
| POST | `api/v1/store/orders/{id:guid}/cancel` | `StoreCartController.CancelOrder` | Guest/customer ownership or order-grant/proof flow; D2+ review |
| POST | `api/v1/store/orders/{id:guid}/payment-proofs` | `StoreCartController.SubmitProof` | Guest/customer ownership or order-grant/proof flow; D2+ review |
| POST | `api/v1/store/orders/{id:guid}/request-code` | `WebReviewController.RequestCode` | Guest/customer ownership or order-grant/proof flow; D2+ review |
| POST | `api/v1/store/orders/{id:guid}/reviews` | `StoreCartController.Review` | Guest/customer ownership or order-grant/proof flow; D2+ review |
| POST | `api/v1/store/orders/{id:guid}/tracking-grant` | `StoreCartController.IssueTracking` | Guest/customer ownership or order-grant/proof flow; D2+ review |
| POST | `api/v1/store/orders/{id:guid}/verify-code` | `WebReviewController.VerifyCode` | Guest/customer ownership or order-grant/proof flow; D2+ review |
| POST | `api/v1/store/orders` | `StoreCartController.SubmitOrder` | Guest/customer ownership or order-grant/proof flow; D2+ review |
| POST | `api/v1/supplier-accounts/{supplierId:int}/adjust` | `SupplierAccountsController.Adjust` | Staff: SupplierAccounts.Adjust |
| POST | `api/v1/supplier-payments/{id:long}/void` | `SupplierPaymentsController.Void` | Staff: SupplierPayments.Void |
| POST | `api/v1/supplier-payments` | `SupplierPaymentsController.Create` | Staff: SupplierPayments.Create |
| POST | `api/v1/suppliers` | `SuppliersController.Create` | Staff: Suppliers.Create |
| POST | `api/v1/terminals` | `TerminalsController.Create` | Staff: Terminals.Manage |
| POST | `api/v1/users/{id:int}/activate` | `UsersController.Activate` | Staff: Users.Manage |
| POST | `api/v1/users/{id:int}/deactivate` | `UsersController.Deactivate` | Staff: Users.Manage |
| POST | `api/v1/users/{id:int}/reset-password` | `UsersController.ResetPassword` | Staff: Users.Manage |
| POST | `api/v1/users` | `UsersController.Create` | Staff: Users.Manage |
| POST | `api/v1/variant-attributes/{id:int}/values` | `VariantAttributesController.AddValue` | Staff: VariantAttributes.Manage |
| POST | `api/v1/variant-attributes` | `VariantAttributesController.Create` | Staff: VariantAttributes.Manage |
| POST | `api/v1/variants/{id:int}/codes` | `VariantsController.AddCode` | Staff: Products.Update |
| POST | `api/v1/wallets` | `WalletsController.Create` | Staff: Cashbox.ManageAccounts |
| POST | `api/v1/web-admin/categories/{id:long}/activate` | `WebCatalogAdminController.ActivateCategory` | Staff: WebCategories.Update |
| POST | `api/v1/web-admin/categories` | `WebCatalogAdminController.CreateCategory` | Staff: WebCategories.Create |
| POST | `api/v1/web-admin/contact/{id:long}/retry` | `WebContentController.RetryContact` | Staff: WebContact.Update |
| POST | `api/v1/web-admin/orders/{id:long}/confirm` | `WebOrderAdminController.Confirm` | Staff: WebOrders.Approve |
| POST | `api/v1/web-admin/orders/{id:long}/reject` | `WebOrderAdminController.Reject` | Staff: WebOrders.Update |
| POST | `api/v1/web-admin/orders/{id:long}/requote` | `WebOrderAdminController.Requote` | Staff: WebOrders.Update |
| POST | `api/v1/web-admin/orders/{id:long}/returns` | `WebOrderAdminController.PostReturn` | Staff: WebReturns.Create |
| POST | `api/v1/web-admin/orders/{id:long}/review-grant` | `WebReviewController.IssueReview` | Staff: WebOrders.Update |
| POST | `api/v1/web-admin/orders/{id:long}/revoke-guest-access` | `WebReviewController.RevokeGuestAccess` | Staff: WebOrders.Update |
| POST | `api/v1/web-admin/pages` | `WebContentController.CreatePage` | Staff: WebPages.Create |
| POST | `api/v1/web-admin/products/{id:long}/publish` | `WebCatalogAdminController.PublishListing` | Staff: WebProducts.Update |
| POST | `api/v1/web-admin/products/{listingId:long}/images` | `WebImagesAdminController.Upload` | Staff: WebProducts.Update |
| POST | `api/v1/web-admin/products` | `WebCatalogAdminController.CreateListing` | Staff: WebProducts.Create |
| POST | `api/v1/web-admin/proofs/{id:long}/approve` | `WebPaymentProofAdminController.Approve` | Staff: WebPaymentProofs.Approve |
| POST | `api/v1/web-admin/proofs/{id:long}/reject` | `WebPaymentProofAdminController.Reject` | Staff: WebPaymentProofs.Update |
| POST | `api/v1/web-admin/refunds/{id:long}/pay` | `WebRefundAdminController.Pay` | Staff: WebRefunds.Pay |
| POST | `api/v1/web-admin/refusal-balances/{id:long}/resolve` | `WebRefundAdminController.ResolveRefusal` | Staff: WebRefunds.ResolveRefusal |
| POST | `api/v1/web-admin/reviews/{id:long}/hide` | `WebReviewController.Hide` | Staff: Reviews.Delete |
| POST | `api/v1/web-admin/staff` | `WebStaffController.Create` | Owner + Staff: Users.Manage |
| POST | `api/v1/web-admin/videos` | `WebContentController.CreateVideo` | Staff: Videos.Create |
| POST | `api/v1/web-discounts/{id:long}/preview` | `WebDiscountsController.Preview` | Staff: WebDiscounts.View |
| POST | `api/v1/web-discounts/{id:long}/publish` | `WebDiscountsController.Publish` | Staff: WebDiscounts.Approve |
| POST | `api/v1/web-discounts/{id:long}/stop` | `WebDiscountsController.Stop` | Staff: WebDiscounts.Approve |
| POST | `api/v1/web-discounts` | `WebDiscountsController.Create` | Staff: WebDiscounts.Create |
| PUT | `api/v1/branches/{id:int}` | `BranchesController.Update` | Staff: Settings.Update |
| PUT | `api/v1/brands/{id:int}` | `BrandsController.Update` | Staff: Brands.Update |
| PUT | `api/v1/cashbox/branches/{branchId:int:min(1)}/activation` | `CashboxController.Activate` | Staff: Cashbox.Activate |
| PUT | `api/v1/categories/{id:int}` | `CategoriesController.Update` | Staff: Categories.Update |
| PUT | `api/v1/coupons/{id:long}` | `CouponsController.Update` | Staff: Coupons.Update |
| PUT | `api/v1/expense-categories/{id:int}` | `ExpenseCategoriesController.Update` | Staff: Expenses.ManageCategories |
| PUT | `api/v1/offers/{id:long}` | `OffersController.Update` | Staff: Offers.Update |
| PUT | `api/v1/payment-methods/{id:int}` | `PaymentMethodsController.Update` | Staff: PaymentMethods.Update |
| PUT | `api/v1/print-profiles/{id:int}/logo` | `PrintProfilesController.SetLogo` | Staff: Settings.Update |
| PUT | `api/v1/print-profiles/{id:int}` | `PrintProfilesController.Update` | Staff: Settings.Update |
| PUT | `api/v1/product-discounts/{id:long}` | `ProductDiscountsController.Update` | Staff: ProductDiscounts.Update |
| PUT | `api/v1/products/{id:int}/options` | `ProductsController.UpdateOptions` | Staff: Products.Update |
| PUT | `api/v1/products/{id:int}` | `ProductsController.Update` | Staff: Products.Update |
| PUT | `api/v1/roles/{id:int}` | `RolesController.Update` | Staff: Users.Manage |
| PUT | `api/v1/service-machines/{id:long}` | `ServiceMachinesController.Rename` | Staff: ServiceProviders.Update |
| PUT | `api/v1/service-providers/{id:long}` | `ServiceProvidersController.Rename` | Staff: ServiceProviders.Update |
| PUT | `api/v1/settings` | `SettingsController.Update` | Staff: Settings.Update |
| PUT | `api/v1/shipping-companies/{id:int}` | `ShippingCompaniesController.Update` | Staff: ShippingCompanies.Update |
| PUT | `api/v1/stock-counts/{id:int}/lines` | `StockCountsController.SaveLines` | Staff: Stocktake.Create |
| PUT | `api/v1/store/cart/items/{id:long}` | `StoreCartController.Set` | Guest/customer ownership or order-grant/proof flow; D2+ review |
| PUT | `api/v1/store/me/addresses/{id:long}` | `StoreAddressesController.Update` | Customer session; object ownership in service |
| PUT | `api/v1/suppliers/{id:int}/identity/back-image` | `SuppliersController.SetBackImage` | Staff: Suppliers.Update |
| PUT | `api/v1/suppliers/{id:int}/identity/front-image` | `SuppliersController.SetFrontImage` | Staff: Suppliers.Update |
| PUT | `api/v1/suppliers/{id:int}` | `SuppliersController.Update` | Staff: Suppliers.Update |
| PUT | `api/v1/terminals/{id:int}/printers/{kind}` | `TerminalsController.SetPrinter` | Staff: Settings.Update |
| PUT | `api/v1/terminals/{id:int}` | `TerminalsController.Update` | Staff: Terminals.Manage |
| PUT | `api/v1/users/{id:int}/permissions` | `UsersController.SetPermissions` | Staff: Users.Manage |
| PUT | `api/v1/users/{id:int}` | `UsersController.Update` | Staff: Users.Manage |
| PUT | `api/v1/variant-attribute-values/{id:int}` | `VariantAttributesController.UpdateValue` | Staff: VariantAttributes.Manage |
| PUT | `api/v1/variant-attributes/{id:int}` | `VariantAttributesController.Update` | Staff: VariantAttributes.Manage |
| PUT | `api/v1/variants/{id:int}` | `VariantsController.Update` | Staff: Products.Update |
| PUT | `api/v1/wallets/{id:long}` | `WalletsController.Update` | Staff: Cashbox.ManageAccounts |
| PUT | `api/v1/web-admin/categories/{id:long}` | `WebCatalogAdminController.UpdateCategory` | Staff: WebCategories.Update |
| PUT | `api/v1/web-admin/pages/{id:long}` | `WebContentController.UpdatePage` | Staff: WebPages.Update |
| PUT | `api/v1/web-admin/products/{id:long}` | `WebCatalogAdminController.UpdateListing` | Staff: WebProducts.Update |
| PUT | `api/v1/web-admin/products/{listingId:long}/images/{id:long}` | `WebImagesAdminController.Update` | Staff: WebProducts.Update |
| PUT | `api/v1/web-admin/settings/branches/{branchId:int}/contact` | `WebStoreSettingsController.UpdateContact` | Owner + Staff: Settings.Update |
| PUT | `api/v1/web-admin/settings/branches/{branchId:int}/delivery-routes/{governorateId:int}` | `WebStoreSettingsController.UpdateRoute` | Owner + Staff: Settings.Update |
| PUT | `api/v1/web-admin/settings/branches/{branchId:int}` | `WebStoreSettingsController.Update` | Owner + Staff: Settings.Update |
| PUT | `api/v1/web-admin/staff/{id:int}/permissions` | `WebStaffController.SetPermissions` | Owner + Staff: Users.Manage |
| PUT | `api/v1/web-admin/videos/{id:long}` | `WebContentController.UpdateVideo` | Staff: Videos.Update |
| PUT | `api/v1/web-discounts/{id:long}` | `WebDiscountsController.Update` | Staff: WebDiscounts.Update |
