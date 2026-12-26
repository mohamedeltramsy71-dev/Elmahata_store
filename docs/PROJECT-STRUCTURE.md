# هيكل المشروع

## إضافات المجموعة ٩

| الموضع | المسؤولية |
| --- | --- |
| `backend/src/Elmahata.Domain/WebStore/` | إعدادات الموقع وكيانات الكتالوج والسلة والطلبات والمراجعات والسجلات المالية الخاصة بالموقع. |
| `backend/src/Elmahata.Application/WebStore/` | الهوية والنشر والتسعير والإتمام والحجز والتنفيذ والإثباتات والرد المالي والتقارير. |
| `backend/src/Elmahata.API/Controllers/Store*.cs` و`Web*.cs` | المتجر العام وإدارة الموقع. `Services/WebOrderExpiryWorker.cs` يعالج الطلبات المنتهية. |
| `backend/src/Elmahata.Infrastructure/Persistence/` | خرائط EF وترحيلات المتجر من `AddWebStoreFoundation` إلى `AddWebContent`. |
| `backend/tests/Elmahata.IntegrationTests/` | اختبارات الرحلة الكاملة وحقوق الوصول ومطابقة SQL والترقية والاسترجاع. |
| `docs/plans/` و`docs/deploy/` | [مصفوفة التغطية](plans/GROUP-09-CLOSURE.md)، [تسليم Angular](plans/GROUP-09-ANGULAR-HANDOFF.md)، ودليل تجربة النشر. |


## إضافات المجموعة ٨

| الموضع | المسؤولية |
| --- | --- |
| `backend/src/Elmahata.Domain/ServiceProviders/` | كيانات الخدمات وقواعد الرصيد والإقفال والتصحيح. |
| `backend/src/Elmahata.Application/ServiceProviders/` | دليل الشركات والماكينات والتوريد والعكس والإقفال والتصحيح والتقارير. |
| `backend/src/Elmahata.Infrastructure/Persistence/` | ترحيل `AddServiceProviderSchema` والخرائط وأقفال SQL وحماية الدليل. |
| `backend/src/Elmahata.API/Controllers/` | واجهات الدليل والماكينات وتقارير شركات الخدمات. |
| `backend/tests/Elmahata.IntegrationTests/` | اختبارات التزامن والصلاحيات والمطابقة والاسترجاع والتصدير. |
| `docs/plans/` و`docs/deploy/` | عقد الديسكتوب ودليل النشر و`05-group8-service-reconcile.sql`. |

## إضافات المجموعة 7

| الموضع | المسؤولية |
| --- | --- |
| `backend/src/Elmahata.Domain/Shipping/` | كيانات الشحن والتعريفات والقيود وحالات الشحن، وحساب التحصيل والتسويات والرفض. |
| `backend/src/Elmahata.Application/Shipping/` | تسعير الشحن وإنشاء الشحنة وتغيير حالتها وفحص المرتجع، وتسويات الشركات وعكسها وكشوفها وتقاريرها. |
| `backend/src/Elmahata.Application/Finance/ShippingProfit.cs` | احتساب رسوم الشحن المعترف بها وتكاليف الشركات في تقرير الربح. |
| `backend/src/Elmahata.Infrastructure/Persistence/` | خرائط الشحن والشركات، أقفال الصفوف والتعريفات، والترحيلات الثلاثة للشحن وتعريفة البيع وفحص المرتجع. |
| `backend/src/Elmahata.API/Controllers/` | دلائل الشركات والمحافظات والتعريفات، وعمليات الشحن والتسويات وتقاريرها. |
| `backend/tests/Elmahata.IntegrationTests/` | فحوص البيع والشحن وعزل الفروع، وعقد المتجر، وتجربة الترحيل والاسترجاع ومطابقة SQL. |
| `docs/plans/` و`docs/deploy/` | عقد تسليم المجموعة 9، ودليل التشغيل واستعلامات المراجعة والمطابقة. |

## إضافات المجموعة 6

| الموضع | المسؤولية |
| --- | --- |
| `backend/src/Elmahata.Domain/Promotions/` | قواعد اختيار العروض والشرائح وتوزيع القسائم، والكيانات التي تحفظ الإصدارات والتسعير والحصص. |
| `backend/src/Elmahata.Application/Promotions/` | إدارة الحملات والقسائم، عقد تسعير الموقع ومعاملات الطلب، وتقارير الخصومات. |
| `backend/src/Elmahata.Application/Sales/CashierPromotionPricing.cs` | تسعير الكاشير وحفظ تفاصيل الخصم وربطها بالتصحيحات. |
| `backend/src/Elmahata.Infrastructure/Persistence/` | خرائط المجموعة 6، ترتيب أقفال الحصص، والترحيلات الثلاثة الخاصة بالعروض والقسائم وحجوزات الموقع ومرتجعاته. |
| `backend/src/Elmahata.API/Controllers/` | إدارة خصومات المحل والموقع والعروض والقسائم، وتقرير الخصومات. عقد طلبات الموقع يعمل في طبقة Application. |
| `backend/tests/Elmahata.IntegrationTests/` | تغطية الترحيلات والنشر والتوزيع والحجز والتصحيح والتقارير، وفحوصات الإقفال في `Group6GateTests.cs`. |
| `docs/plans/` و`docs/deploy/` | خطة التنفيذ وعقد تسليم المجموعة 9 والتقارير واستعلامات مراجعة الترحيل. |

## جرد مرجعي عند إقفال المجموعة 4

هذا الجرد يسجل 730 ملفًا عند إقفال المجموعة 4. تغطي الإضافات أعلاه المواضع الجديدة الخاصة بالمجموعة 6.

## 1. نظرة عامة

| المجلد | الغرض | عدد الملفات |
| --- | --- | --- |
| `backend/src/Elmahata.Domain/` | الكيانات والقواعد البسيطة، بلا اعتماد على أي طبقة | 103 |
| `backend/src/Elmahata.Application/` | منطق العمل والخدمات والواجهات (يعتمد على Domain وEF Core فقط) | 260 |
| `backend/src/Elmahata.Infrastructure/` | قاعدة البيانات والـ Migrations والأمان والترقيم (يعتمد على Application) | 74 |
| `backend/src/Elmahata.API/` | الـ Controllers وإعدادات الـ Middleware والأمان (نقطة التشغيل) | 100 |
| `backend/tests/Elmahata.UnitTests/` | اختبارات الوحدات | 45 |
| `backend/tests/Elmahata.ArchitectureTests/` | الاختبارات المعمارية | 8 |
| `backend/tests/Elmahata.IntegrationTests/` | اختبارات التكامل على SQL Server | 107 |
| `docs/` | الوثائق وملفات النشر | 23 |
| `.github/` | خط CI | 1 |

اتجاه الاعتماد: `Domain` ← `Application` ← `Infrastructure` ← `API`. يفرضه الاختبار المعماري `LayerDependencyTests`.

## 2. الشجرة الكاملة

```text
Elmahata_store/
├── .config/
│   └── dotnet-tools.json
├── .github/
│   └── workflows/
│       └── ci.yml
├── backend/
│   ├── src/
│   │   ├── Elmahata.API/
│   │   │   ├── Activity/
│   │   │   │   ├── ActivityRegistration.cs
│   │   │   │   └── HttpRequestOrigin.cs
│   │   │   ├── Branches/
│   │   │   │   └── BranchRegistration.cs
│   │   │   ├── Catalog/
│   │   │   │   └── CatalogRegistration.cs
│   │   │   ├── Common/
│   │   │   │   ├── ErrorResponses.cs
│   │   │   │   └── KebabCaseParameterTransformer.cs
│   │   │   ├── Controllers/
│   │   │   │   ├── ActivityLogsController.cs
│   │   │   │   ├── ApiControllerBase.cs
│   │   │   │   ├── AppController.cs
│   │   │   │   ├── AuthController.cs
│   │   │   │   ├── BranchesController.cs
│   │   │   │   ├── BrandsController.cs
│   │   │   │   ├── CategoriesController.cs
│   │   │   │   ├── CodesController.cs
│   │   │   │   ├── CustomerPaymentsController.cs
│   │   │   │   ├── CustomersController.cs
│   │   │   │   ├── ExchangesController.cs
│   │   │   │   ├── ImportsController.cs
│   │   │   │   ├── PaymentMethodsController.cs
│   │   │   │   ├── PermissionsController.cs
│   │   │   │   ├── PrintProfilesController.cs
│   │   │   │   ├── ProductsController.cs
│   │   │   │   ├── PurchaseInvoicesController.cs
│   │   │   │   ├── PurchaseReturnsController.cs
│   │   │   │   ├── RolesController.cs
│   │   │   │   ├── SaleInvoicesController.cs
│   │   │   │   ├── SaleMovementController.cs
│   │   │   │   ├── SaleReturnsController.cs
│   │   │   │   ├── SerialUnitsController.cs
│   │   │   │   ├── SettingsController.cs
│   │   │   │   ├── ShiftsController.cs
│   │   │   │   ├── StockController.cs
│   │   │   │   ├── StockCountsController.cs
│   │   │   │   ├── SupplierAccountsController.cs
│   │   │   │   ├── SupplierPaymentsController.cs
│   │   │   │   ├── SupplierReportsController.cs
│   │   │   │   ├── SuppliersController.cs
│   │   │   │   ├── TerminalsController.cs
│   │   │   │   ├── UsersController.cs
│   │   │   │   ├── VariantAttributesController.cs
│   │   │   │   └── VariantsController.cs
│   │   │   ├── Dates/
│   │   │   │   ├── UtcDateRegistration.cs
│   │   │   │   ├── UtcDateTimeJsonConverter.cs
│   │   │   │   ├── UtcDateTimeModelBinder.cs
│   │   │   │   ├── UtcDateTimeModelBinderProvider.cs
│   │   │   │   └── UtcDateTimeText.cs
│   │   │   ├── Documentation/
│   │   │   │   └── ApiDocumentationRegistration.cs
│   │   │   ├── Errors/
│   │   │   │   ├── ApiProblem.cs
│   │   │   │   ├── CorrelationIdMiddleware.cs
│   │   │   │   ├── ErrorHandlingRegistration.cs
│   │   │   │   ├── GlobalExceptionHandler.cs
│   │   │   │   ├── ProblemResult.cs
│   │   │   │   ├── StatusCodeProblems.cs
│   │   │   │   └── ValidationResponses.cs
│   │   │   ├── Health/
│   │   │   │   ├── DatabaseHealthCheck.cs
│   │   │   │   ├── HealthRegistration.cs
│   │   │   │   └── HealthResponse.cs
│   │   │   ├── Idempotency/
│   │   │   │   ├── IdempotencyCleanupService.cs
│   │   │   │   ├── IdempotencyFilter.cs
│   │   │   │   ├── IdempotencyRegistration.cs
│   │   │   │   └── IdempotentAttribute.cs
│   │   │   ├── Logging/
│   │   │   │   ├── LoggingRegistration.cs
│   │   │   │   ├── LogSettings.cs
│   │   │   │   └── RequestLoggingMiddleware.cs
│   │   │   ├── Payments/
│   │   │   │   └── PaymentMethodRegistration.cs
│   │   │   ├── Printing/
│   │   │   │   └── PrintProfileRegistration.cs
│   │   │   ├── Properties/
│   │   │   │   └── launchSettings.json
│   │   │   ├── Purchasing/
│   │   │   │   └── PurchasingRegistration.cs
│   │   │   ├── Sales/
│   │   │   │   └── SalesRegistration.cs
│   │   │   ├── Security/
│   │   │   │   ├── AllowBeforePasswordChangeAttribute.cs
│   │   │   │   ├── ClaimsPrincipalExtensions.cs
│   │   │   │   ├── CorsSettings.cs
│   │   │   │   ├── HasPermissionAttribute.cs
│   │   │   │   ├── HttpCurrentUser.cs
│   │   │   │   ├── JwtBearerOptionsSetup.cs
│   │   │   │   ├── NetworkProtectionRegistration.cs
│   │   │   │   ├── PasswordChangeGate.cs
│   │   │   │   ├── PermissionAuthorization.cs
│   │   │   │   ├── PermissionPolicyProvider.cs
│   │   │   │   ├── RateLimitPolicies.cs
│   │   │   │   ├── RateLimitSettings.cs
│   │   │   │   ├── RefreshCookie.cs
│   │   │   │   ├── SecurityHeadersMiddleware.cs
│   │   │   │   └── SecurityRegistration.cs
│   │   │   ├── Settings/
│   │   │   │   └── SettingsRegistration.cs
│   │   │   ├── Shifts/
│   │   │   │   └── ShiftRegistration.cs
│   │   │   ├── Stock/
│   │   │   │   └── StockRegistration.cs
│   │   │   ├── Suppliers/
│   │   │   │   └── SupplierRegistration.cs
│   │   │   ├── Users/
│   │   │   │   └── UserManagementRegistration.cs
│   │   │   ├── Versioning/
│   │   │   │   ├── AllowAnyClientVersionAttribute.cs
│   │   │   │   ├── AppInfoResponse.cs
│   │   │   │   ├── ClientVersion.cs
│   │   │   │   ├── ClientVersionGate.cs
│   │   │   │   ├── ClientVersionSettings.cs
│   │   │   │   ├── ServerVersion.cs
│   │   │   │   └── VersioningRegistration.cs
│   │   │   ├── appsettings.Development.json
│   │   │   ├── appsettings.json
│   │   │   ├── Elmahata.API.csproj
│   │   │   └── Program.cs
│   │   ├── Elmahata.Application/
│   │   │   ├── Abstractions/
│   │   │   │   ├── AccessToken.cs
│   │   │   │   ├── IActivityLogger.cs
│   │   │   │   ├── IAppDbContext.cs
│   │   │   │   ├── IBusinessCalendar.cs
│   │   │   │   ├── IBusinessCalendarProvider.cs
│   │   │   │   ├── IClock.cs
│   │   │   │   ├── ICurrentUser.cs
│   │   │   │   ├── ICustomerBalanceLock.cs
│   │   │   │   ├── IDatabasePing.cs
│   │   │   │   ├── IPasswordHasher.cs
│   │   │   │   ├── IPiiProtector.cs
│   │   │   │   ├── IRefreshTokenGenerator.cs
│   │   │   │   ├── IRequestOrigin.cs
│   │   │   │   ├── ISaleInvoiceLock.cs
│   │   │   │   ├── ISaveConflictDetector.cs
│   │   │   │   ├── ISerialLock.cs
│   │   │   │   ├── IShiftRowLock.cs
│   │   │   │   ├── IStockRowLock.cs
│   │   │   │   ├── ISupplierBalanceLock.cs
│   │   │   │   ├── ITemporaryPasswordGenerator.cs
│   │   │   │   ├── ITokenService.cs
│   │   │   │   ├── IUserLock.cs
│   │   │   │   └── UtcRange.cs
│   │   │   ├── Activity/
│   │   │   │   ├── ActivityActions.cs
│   │   │   │   ├── ActivityActor.cs
│   │   │   │   ├── ActivityEntityTypes.cs
│   │   │   │   ├── ActivityEntry.cs
│   │   │   │   ├── ActivityLogger.cs
│   │   │   │   ├── ActivityLogItem.cs
│   │   │   │   ├── ActivityLogQuery.cs
│   │   │   │   ├── ActivityLogService.cs
│   │   │   │   └── ActivityValues.cs
│   │   │   ├── Authentication/
│   │   │   │   ├── AuthErrors.cs
│   │   │   │   ├── AuthRequests.cs
│   │   │   │   ├── AuthResponse.cs
│   │   │   │   ├── AuthService.cs
│   │   │   │   ├── AuthTokens.cs
│   │   │   │   ├── AuthUser.cs
│   │   │   │   ├── ClientInfo.cs
│   │   │   │   ├── ProfileService.cs
│   │   │   │   ├── SessionSettings.cs
│   │   │   │   ├── UnknownUserPasswordHash.cs
│   │   │   │   └── UserProfile.cs
│   │   │   ├── Authorization/
│   │   │   │   ├── PermissionCatalog.cs
│   │   │   │   ├── PermissionDefinition.cs
│   │   │   │   ├── PermissionListItem.cs
│   │   │   │   ├── PermissionListService.cs
│   │   │   │   ├── PermissionService.cs
│   │   │   │   ├── SystemRoles.cs
│   │   │   │   └── UserAccess.cs
│   │   │   ├── Branches/
│   │   │   │   ├── BranchDetails.cs
│   │   │   │   ├── BranchErrors.cs
│   │   │   │   ├── BranchReader.cs
│   │   │   │   ├── BranchRequests.cs
│   │   │   │   ├── BranchService.cs
│   │   │   │   └── BranchSnapshot.cs
│   │   │   ├── Catalog/
│   │   │   │   ├── BrandDetails.cs
│   │   │   │   ├── BrandErrors.cs
│   │   │   │   ├── BrandReader.cs
│   │   │   │   ├── BrandRequests.cs
│   │   │   │   ├── BrandService.cs
│   │   │   │   ├── BrandSnapshot.cs
│   │   │   │   ├── CatalogAccess.cs
│   │   │   │   ├── CategoryDetails.cs
│   │   │   │   ├── CategoryErrors.cs
│   │   │   │   ├── CategoryReader.cs
│   │   │   │   ├── CategoryRequests.cs
│   │   │   │   ├── CategoryService.cs
│   │   │   │   ├── CategorySnapshot.cs
│   │   │   │   ├── ProductCodeDetails.cs
│   │   │   │   ├── ProductCodeErrors.cs
│   │   │   │   ├── ProductCodeRequests.cs
│   │   │   │   ├── ProductCodeService.cs
│   │   │   │   ├── ProductDetails.cs
│   │   │   │   ├── ProductErrors.cs
│   │   │   │   ├── ProductNaming.cs
│   │   │   │   ├── ProductReader.cs
│   │   │   │   ├── ProductRequests.cs
│   │   │   │   ├── ProductService.cs
│   │   │   │   ├── ProductSnapshot.cs
│   │   │   │   ├── VariantAttributeDetails.cs
│   │   │   │   ├── VariantAttributeErrors.cs
│   │   │   │   ├── VariantAttributeReader.cs
│   │   │   │   ├── VariantAttributeRequests.cs
│   │   │   │   ├── VariantAttributeService.cs
│   │   │   │   ├── VariantAttributeSnapshot.cs
│   │   │   │   ├── VariantLabelReader.cs
│   │   │   │   ├── VariantLookupReader.cs
│   │   │   │   └── VariantNamer.cs
│   │   │   ├── Common/
│   │   │   │   ├── CashAmountAttribute.cs
│   │   │   │   ├── Error.cs
│   │   │   │   ├── ErrorCodes.cs
│   │   │   │   ├── ErrorType.cs
│   │   │   │   ├── MillimetersAttribute.cs
│   │   │   │   ├── PagedResult.cs
│   │   │   │   ├── Result.cs
│   │   │   │   ├── ResultOfT.cs
│   │   │   │   └── ValidationMessages.cs
│   │   │   ├── Customers/
│   │   │   │   ├── CustomerDetails.cs
│   │   │   │   ├── CustomerLedgerWriter.cs
│   │   │   │   ├── CustomerPaymentModels.cs
│   │   │   │   ├── CustomerPaymentService.cs
│   │   │   │   ├── CustomerRequests.cs
│   │   │   │   ├── CustomerService.cs
│   │   │   │   └── CustomerStatementReader.cs
│   │   │   ├── Idempotency/
│   │   │   │   ├── IdempotencyDecision.cs
│   │   │   │   ├── IdempotencyOutcome.cs
│   │   │   │   ├── IdempotencyService.cs
│   │   │   │   ├── IdempotentRequest.cs
│   │   │   │   └── StoredResponse.cs
│   │   │   ├── Imports/
│   │   │   │   ├── IFileHasher.cs
│   │   │   │   ├── ImportErrors.cs
│   │   │   │   ├── ImportModels.cs
│   │   │   │   ├── ImportPlan.cs
│   │   │   │   ├── ImportReader.cs
│   │   │   │   ├── ProductImportApplyService.cs
│   │   │   │   ├── ProductImportPlanner.cs
│   │   │   │   ├── ProductImportPreviewService.cs
│   │   │   │   └── ProductSheet.cs
│   │   │   ├── Numbering/
│   │   │   │   ├── DefaultDocumentSequences.cs
│   │   │   │   ├── DocumentNumber.cs
│   │   │   │   ├── DocumentNumberFormat.cs
│   │   │   │   └── IDocumentNumberService.cs
│   │   │   ├── Payments/
│   │   │   │   ├── PaymentMethodDetails.cs
│   │   │   │   ├── PaymentMethodErrors.cs
│   │   │   │   ├── PaymentMethodReader.cs
│   │   │   │   ├── PaymentMethodRequests.cs
│   │   │   │   ├── PaymentMethodService.cs
│   │   │   │   └── PaymentMethodSnapshot.cs
│   │   │   ├── Printing/
│   │   │   │   ├── DefaultPrintProfiles.cs
│   │   │   │   ├── PrintLogoFile.cs
│   │   │   │   ├── PrintProfileDetails.cs
│   │   │   │   ├── PrintProfileErrors.cs
│   │   │   │   ├── PrintProfileListQuery.cs
│   │   │   │   ├── PrintProfileMapping.cs
│   │   │   │   ├── PrintProfileReader.cs
│   │   │   │   ├── PrintProfileRequests.cs
│   │   │   │   ├── PrintProfileService.cs
│   │   │   │   ├── TerminalPrinterDetails.cs
│   │   │   │   ├── TerminalPrinterErrors.cs
│   │   │   │   ├── TerminalPrinterReader.cs
│   │   │   │   ├── TerminalPrinterRequests.cs
│   │   │   │   └── TerminalPrinterService.cs
│   │   │   ├── Purchasing/
│   │   │   │   ├── PurchaseInvoiceErrors.cs
│   │   │   │   ├── PurchaseInvoiceModels.cs
│   │   │   │   ├── PurchaseInvoiceReader.cs
│   │   │   │   ├── PurchaseInvoiceService.cs
│   │   │   │   ├── PurchaseReturnErrors.cs
│   │   │   │   ├── PurchaseReturnModels.cs
│   │   │   │   ├── PurchaseReturnReader.cs
│   │   │   │   ├── PurchaseReturnService.cs
│   │   │   │   ├── SupplierPaymentErrors.cs
│   │   │   │   ├── SupplierPaymentModels.cs
│   │   │   │   ├── SupplierPaymentReader.cs
│   │   │   │   ├── SupplierPaymentService.cs
│   │   │   │   ├── SupplierPaymentShiftLock.cs
│   │   │   │   ├── SupplierReportModels.cs
│   │   │   │   └── SupplierReportReader.cs
│   │   │   ├── Roles/
│   │   │   │   ├── RoleErrors.cs
│   │   │   │   ├── RoleReader.cs
│   │   │   │   ├── RoleRequests.cs
│   │   │   │   ├── RoleResponses.cs
│   │   │   │   ├── RoleService.cs
│   │   │   │   └── RoleSnapshot.cs
│   │   │   ├── Sales/
│   │   │   │   ├── CashierDetails.cs
│   │   │   │   ├── CashierItemReader.cs
│   │   │   │   ├── CashierRequests.cs
│   │   │   │   ├── CashierStockReader.cs
│   │   │   │   ├── ISaleDocumentFiles.cs
│   │   │   │   ├── PostedSale.cs
│   │   │   │   ├── PostSaleRequest.cs
│   │   │   │   ├── SaleCancellationService.cs
│   │   │   │   ├── SaleCorrectionLocks.cs
│   │   │   │   ├── SaleCorrectionModels.cs
│   │   │   │   ├── SaleDocumentReader.cs
│   │   │   │   ├── SaleInvoiceQueries.cs
│   │   │   │   ├── SaleInvoiceReader.cs
│   │   │   │   ├── SaleMovementReader.cs
│   │   │   │   ├── SalePostingPayments.cs
│   │   │   │   ├── SalePostingService.cs
│   │   │   │   ├── SalePreviewService.cs
│   │   │   │   ├── SaleRefundWriter.cs
│   │   │   │   ├── SaleReportScope.cs
│   │   │   │   ├── SaleReturnPreparation.cs
│   │   │   │   ├── SaleReturnService.cs
│   │   │   │   ├── SaleReturnStockWriter.cs
│   │   │   │   ├── SaleShiftResolver.cs
│   │   │   │   └── SaleStockReader.cs
│   │   │   ├── Security/
│   │   │   │   └── TokenClaims.cs
│   │   │   ├── Settings/
│   │   │   │   ├── DefaultSettings.cs
│   │   │   │   ├── SettingKeys.cs
│   │   │   │   ├── SettingNormalizer.cs
│   │   │   │   ├── SettingsDetails.cs
│   │   │   │   ├── SettingsErrors.cs
│   │   │   │   ├── SettingsReader.cs
│   │   │   │   ├── SettingsRequests.cs
│   │   │   │   └── SettingsService.cs
│   │   │   ├── Shifts/
│   │   │   │   ├── IShiftCashCalculator.cs
│   │   │   │   ├── ShiftCashCalculator.cs
│   │   │   │   ├── ShiftCloseAttempt.cs
│   │   │   │   ├── ShiftCount.cs
│   │   │   │   ├── ShiftDetails.cs
│   │   │   │   ├── ShiftErrors.cs
│   │   │   │   ├── ShiftListItem.cs
│   │   │   │   ├── ShiftListQuery.cs
│   │   │   │   ├── ShiftReader.cs
│   │   │   │   ├── ShiftRequests.cs
│   │   │   │   └── ShiftService.cs
│   │   │   ├── Stock/
│   │   │   │   ├── IProductUnitService.cs
│   │   │   │   ├── IStockService.cs
│   │   │   │   ├── ProductUnitDetails.cs
│   │   │   │   ├── ProductUnitErrors.cs
│   │   │   │   ├── ProductUnitOperationService.cs
│   │   │   │   ├── ProductUnitQueries.cs
│   │   │   │   ├── ProductUnitReader.cs
│   │   │   │   ├── ProductUnitRequests.cs
│   │   │   │   ├── ProductUnitService.cs
│   │   │   │   ├── StockBranchResolver.cs
│   │   │   │   ├── StockCountEntryService.cs
│   │   │   │   ├── StockCountErrors.cs
│   │   │   │   ├── StockCountItems.cs
│   │   │   │   ├── StockCountPostingService.cs
│   │   │   │   ├── StockCountReader.cs
│   │   │   │   ├── StockCountRequests.cs
│   │   │   │   ├── StockCountService.cs
│   │   │   │   ├── StockDetails.cs
│   │   │   │   ├── StockErrors.cs
│   │   │   │   ├── StockLockOrder.cs
│   │   │   │   ├── StockLockTarget.cs
│   │   │   │   ├── StockOperationRequests.cs
│   │   │   │   ├── StockOperationService.cs
│   │   │   │   ├── StockQueries.cs
│   │   │   │   ├── StockReader.cs
│   │   │   │   ├── StockRequests.cs
│   │   │   │   └── StockService.cs
│   │   │   ├── Suppliers/
│   │   │   │   ├── SupplierAccountModels.cs
│   │   │   │   ├── SupplierAccountReader.cs
│   │   │   │   ├── SupplierAccountService.cs
│   │   │   │   ├── SupplierErrors.cs
│   │   │   │   ├── SupplierIdentityImageFile.cs
│   │   │   │   ├── SupplierLedgerWriter.cs
│   │   │   │   ├── SupplierModels.cs
│   │   │   │   ├── SupplierReader.cs
│   │   │   │   └── SupplierService.cs
│   │   │   ├── Terminals/
│   │   │   │   ├── TerminalDetails.cs
│   │   │   │   ├── TerminalErrors.cs
│   │   │   │   ├── TerminalReader.cs
│   │   │   │   ├── TerminalRequests.cs
│   │   │   │   ├── TerminalService.cs
│   │   │   │   └── TerminalSnapshot.cs
│   │   │   ├── Time/
│   │   │   │   ├── BusinessCalendar.cs
│   │   │   │   └── BusinessCalendarProvider.cs
│   │   │   ├── Users/
│   │   │   │   ├── UserErrors.cs
│   │   │   │   ├── UserListQuery.cs
│   │   │   │   ├── UserReader.cs
│   │   │   │   ├── UserRequests.cs
│   │   │   │   ├── UserResponses.cs
│   │   │   │   ├── UserService.cs
│   │   │   │   └── UserSnapshot.cs
│   │   │   └── Elmahata.Application.csproj
│   │   ├── Elmahata.Domain/
│   │   │   ├── Activity/
│   │   │   │   └── ActivityLog.cs
│   │   │   ├── Branches/
│   │   │   │   └── Branch.cs
│   │   │   ├── Catalog/
│   │   │   │   ├── AttributesKey.cs
│   │   │   │   ├── Brand.cs
│   │   │   │   ├── CatalogEnums.cs
│   │   │   │   ├── Category.cs
│   │   │   │   ├── Product.cs
│   │   │   │   ├── ProductCode.cs
│   │   │   │   ├── ProductOption.cs
│   │   │   │   ├── ProductVariant.cs
│   │   │   │   ├── ProductVariantValue.cs
│   │   │   │   ├── SearchNormalizer.cs
│   │   │   │   ├── VariantAttribute.cs
│   │   │   │   └── VariantAttributeValue.cs
│   │   │   ├── Common/
│   │   │   │   ├── AuditableEntity.cs
│   │   │   │   ├── IAppendOnly.cs
│   │   │   │   ├── IBranchOwned.cs
│   │   │   │   ├── ISoftDelete.cs
│   │   │   │   └── Money.cs
│   │   │   ├── Customers/
│   │   │   │   ├── Customer.cs
│   │   │   │   ├── CustomerAccount.cs
│   │   │   │   ├── CustomerBranchBalance.cs
│   │   │   │   ├── CustomerEntry.cs
│   │   │   │   ├── CustomerEntryKind.cs
│   │   │   │   ├── CustomerLedgerRules.cs
│   │   │   │   ├── CustomerPasswordReset.cs
│   │   │   │   ├── CustomerPayment.cs
│   │   │   │   ├── CustomerPaymentDirection.cs
│   │   │   │   ├── CustomerPaymentPurpose.cs
│   │   │   │   ├── CustomerPaymentRules.cs
│   │   │   │   └── EgyptianPhone.cs
│   │   │   ├── Idempotency/
│   │   │   │   └── IdempotencyKey.cs
│   │   │   ├── Identity/
│   │   │   │   ├── IdentityEnums.cs
│   │   │   │   ├── LockoutPolicy.cs
│   │   │   │   ├── LoginAccount.cs
│   │   │   │   ├── PasswordPolicy.cs
│   │   │   │   ├── PasswordViolation.cs
│   │   │   │   ├── Permission.cs
│   │   │   │   ├── RefreshToken.cs
│   │   │   │   ├── Role.cs
│   │   │   │   ├── RolePermission.cs
│   │   │   │   ├── User.cs
│   │   │   │   ├── UserPermission.cs
│   │   │   │   └── UserRole.cs
│   │   │   ├── Imports/
│   │   │   │   └── ImportBatch.cs
│   │   │   ├── Inventory/
│   │   │   │   ├── DamagedStockLevel.cs
│   │   │   │   ├── InventoryEnums.cs
│   │   │   │   ├── ProductUnit.cs
│   │   │   │   ├── SerialNumber.cs
│   │   │   │   ├── StockCount.cs
│   │   │   │   ├── StockCountLine.cs
│   │   │   │   ├── StockCountUnit.cs
│   │   │   │   ├── StockLevel.cs
│   │   │   │   ├── StockMovement.cs
│   │   │   │   ├── StorageLevel.cs
│   │   │   │   ├── VariantBranchCost.cs
│   │   │   │   ├── VariantCost.cs
│   │   │   │   └── WeightedAverageCost.cs
│   │   │   ├── Numbering/
│   │   │   │   ├── DocumentSequence.cs
│   │   │   │   └── DocumentType.cs
│   │   │   ├── Payments/
│   │   │   │   ├── PaymentMethod.cs
│   │   │   │   └── PaymentMethodKind.cs
│   │   │   ├── Printing/
│   │   │   │   ├── BarcodeLabelSettings.cs
│   │   │   │   ├── PrintingEnums.cs
│   │   │   │   ├── PrintProfile.cs
│   │   │   │   ├── ReceiptSettings.cs
│   │   │   │   └── TerminalPrinter.cs
│   │   │   ├── Purchasing/
│   │   │   │   ├── PurchaseCalculator.cs
│   │   │   │   ├── PurchaseInvoice.cs
│   │   │   │   ├── PurchaseInvoiceLine.cs
│   │   │   │   ├── PurchaseReturn.cs
│   │   │   │   ├── PurchaseReturnLine.cs
│   │   │   │   ├── PurchaseReturnUnit.cs
│   │   │   │   ├── PurchasingEnums.cs
│   │   │   │   └── SupplierPayment.cs
│   │   │   ├── Sales/
│   │   │   │   ├── Exchange.cs
│   │   │   │   ├── SaleCalculator.cs
│   │   │   │   ├── SaleCancellation.cs
│   │   │   │   ├── SaleDiscountMode.cs
│   │   │   │   ├── SaleDiscountSource.cs
│   │   │   │   ├── SaleInvoice.cs
│   │   │   │   ├── SaleInvoiceLine.cs
│   │   │   │   ├── SaleInvoiceStatus.cs
│   │   │   │   ├── SaleLineUnit.cs
│   │   │   │   ├── SaleReturn.cs
│   │   │   │   ├── SaleReturnCalculator.cs
│   │   │   │   ├── SaleReturnDisposition.cs
│   │   │   │   ├── SaleReturnLine.cs
│   │   │   │   ├── SaleReturnUnit.cs
│   │   │   │   ├── SaleSettlement.cs
│   │   │   │   └── SalesMoney.cs
│   │   │   ├── Settings/
│   │   │   │   └── AppSetting.cs
│   │   │   ├── Shifts/
│   │   │   │   ├── Shift.cs
│   │   │   │   └── ShiftStatus.cs
│   │   │   ├── Suppliers/
│   │   │   │   ├── EgyptianNationalId.cs
│   │   │   │   ├── Supplier.cs
│   │   │   │   ├── SupplierBranchBalance.cs
│   │   │   │   ├── SupplierEntry.cs
│   │   │   │   ├── SupplierEnums.cs
│   │   │   │   ├── SupplierIdentity.cs
│   │   │   │   └── SupplierLedgerRules.cs
│   │   │   ├── Terminals/
│   │   │   │   └── Terminal.cs
│   │   │   └── Elmahata.Domain.csproj
│   │   └── Elmahata.Infrastructure/
│   │       ├── Exports/
│   │       │   ├── Fonts/
│   │       │   │   ├── DejaVuSans-Bold.ttf
│   │       │   │   ├── DejaVuSans.ttf
│   │       │   │   └── LICENSE-DejaVu.txt
│   │       │   └── SaleDocumentFiles.cs
│   │       ├── Imports/
│   │       │   ├── ClosedXmlProductSheetReader.cs
│   │       │   ├── ClosedXmlProductSheetTemplate.cs
│   │       │   └── Sha256FileHasher.cs
│   │       ├── Numbering/
│   │       │   └── DocumentNumberService.cs
│   │       ├── Persistence/
│   │       │   ├── Configurations/
│   │       │   │   ├── AuditConfigurations.cs
│   │       │   │   ├── CatalogConfigurations.cs
│   │       │   │   ├── CustomerConfigurations.cs
│   │       │   │   ├── CustomerLedgerConfigurations.cs
│   │       │   │   ├── IdentityConfigurations.cs
│   │       │   │   ├── ImportConfigurations.cs
│   │       │   │   ├── InventoryConfigurations.cs
│   │       │   │   ├── OperationsConfigurations.cs
│   │       │   │   ├── OrganizationConfigurations.cs
│   │       │   │   ├── PrintingConfigurations.cs
│   │       │   │   ├── PurchasingConfigurations.cs
│   │       │   │   ├── SalesConfigurations.cs
│   │       │   │   ├── SignInColumns.cs
│   │       │   │   └── SuppliersConfigurations.cs
│   │       │   ├── Interceptors/
│   │       │   │   ├── AppendOnlyGuard.cs
│   │       │   │   ├── AuditInterceptor.cs
│   │       │   │   ├── ChangeInspectionInterceptor.cs
│   │       │   │   ├── ClosedShiftGuard.cs
│   │       │   │   └── ClosedStockCountGuard.cs
│   │       │   ├── Migrations/
│   │       │   │   ├── 20261128203941_InitialFoundation.cs
│   │       │   │   ├── 20261128203941_InitialFoundation.Designer.cs
│   │       │   │   ├── 20261130044424_ActivityLogForeignKeys.cs
│   │       │   │   ├── 20261130044424_ActivityLogForeignKeys.Designer.cs
│   │       │   │   ├── 20261201183716_AddShiftListIndexes.cs
│   │       │   │   ├── 20261201183716_AddShiftListIndexes.Designer.cs
│   │       │   │   ├── 20261202132400_AddPrintProfileNameIndex.cs
│   │       │   │   ├── 20261202132400_AddPrintProfileNameIndex.Designer.cs
│   │       │   │   ├── 20261205135730_AddCatalogAndInventory.cs
│   │       │   │   ├── 20261205135730_AddCatalogAndInventory.Designer.cs
│   │       │   │   ├── 20261211112241_AddSuppliersAndPurchasing.cs
│   │       │   │   ├── 20261211112241_AddSuppliersAndPurchasing.Designer.cs
│   │       │   │   ├── 20261211232948_AddCustomersAndSales.cs
│   │       │   │   ├── 20261211232948_AddCustomersAndSales.Designer.cs
│   │       │   │   ├── 20261212005809_SnapshotCustomerPaymentMethod.cs
│   │       │   │   ├── 20261212005809_SnapshotCustomerPaymentMethod.Designer.cs
│   │       │   │   ├── 20261212013430_SnapshotSupplierPaymentKind.cs
│   │       │   │   ├── 20261212013430_SnapshotSupplierPaymentKind.Designer.cs
│   │       │   │   ├── 20261212021127_EnableDamagedSaleReturns.cs
│   │       │   │   ├── 20261212021127_EnableDamagedSaleReturns.Designer.cs
│   │       │   │   └── AppDbContextModelSnapshot.cs
│   │       │   ├── Seeding/
│   │       │   │   └── DatabaseSeeder.cs
│   │       │   ├── AppDbContext.cs
│   │       │   ├── ConnectionStringPolicy.cs
│   │       │   ├── CustomerBalanceLock.cs
│   │       │   ├── DatabasePing.cs
│   │       │   ├── DesignTimeDbContextFactory.cs
│   │       │   ├── SaleInvoiceLock.cs
│   │       │   ├── SaveConflictDetector.cs
│   │       │   ├── SerialLock.cs
│   │       │   ├── ShiftRowLock.cs
│   │       │   ├── StockRowLock.cs
│   │       │   ├── SupplierBalanceLock.cs
│   │       │   └── UserRowLock.cs
│   │       ├── Security/
│   │       │   ├── AesGcmPiiProtector.cs
│   │       │   ├── JwtSettings.cs
│   │       │   ├── JwtSettingsValidator.cs
│   │       │   ├── JwtTokenService.cs
│   │       │   ├── Pbkdf2PasswordHasher.cs
│   │       │   ├── PiiEncryptionSettings.cs
│   │       │   ├── PiiEncryptionSettingsValidator.cs
│   │       │   ├── RefreshTokenGenerator.cs
│   │       │   └── TemporaryPasswordGenerator.cs
│   │       ├── Time/
│   │       │   └── SystemClock.cs
│   │       ├── DatabaseInitialization.cs
│   │       ├── DependencyInjection.cs
│   │       └── Elmahata.Infrastructure.csproj
│   ├── tests/
│   │   ├── Elmahata.ArchitectureTests/
│   │   │   ├── Support/
│   │   │   │   ├── CallScanner.cs
│   │   │   │   └── Layers.cs
│   │   │   ├── CodingRuleTests.cs
│   │   │   ├── ControllerConventionTests.cs
│   │   │   ├── Elmahata.ArchitectureTests.csproj
│   │   │   ├── LayerDependencyTests.cs
│   │   │   ├── NamespaceTests.cs
│   │   │   └── ValidationMessageTests.cs
│   │   ├── Elmahata.IntegrationTests/
│   │   │   ├── Support/
│   │   │   │   ├── AccessProbeController.cs
│   │   │   │   ├── AccessTest.cs
│   │   │   │   ├── ApiFactory.cs
│   │   │   │   ├── DatabaseTest.cs
│   │   │   │   ├── DatabaseTestGroup.cs
│   │   │   │   ├── DateProbeController.cs
│   │   │   │   ├── ErrorProbeController.cs
│   │   │   │   ├── IdempotencyProbeController.cs
│   │   │   │   ├── NetworkTest.cs
│   │   │   │   ├── RemoteAddressFilter.cs
│   │   │   │   ├── RequestAwareCurrentUser.cs
│   │   │   │   ├── TestClock.cs
│   │   │   │   ├── TestCurrentUser.cs
│   │   │   │   └── TestDatabaseGuard.cs
│   │   │   ├── ActivityLogTests.cs
│   │   │   ├── ActivityRecordingTests.cs
│   │   │   ├── ApiDocumentationTests.cs
│   │   │   ├── AuditPersistenceTests.cs
│   │   │   ├── AuthEndpointsTests.cs
│   │   │   ├── AuthorizationTests.cs
│   │   │   ├── AuthServiceTests.cs
│   │   │   ├── BranchIsolationTests.cs
│   │   │   ├── BranchSeparationTests.cs
│   │   │   ├── BranchTests.cs
│   │   │   ├── BrandTests.cs
│   │   │   ├── BrowserSecurityTests.cs
│   │   │   ├── BusinessCalendarProviderTests.cs
│   │   │   ├── CashierDraftTests.cs
│   │   │   ├── CatalogConstraintTests.cs
│   │   │   ├── CatalogTestBase.cs
│   │   │   ├── CategoryTests.cs
│   │   │   ├── ClientVersionTests.cs
│   │   │   ├── CustomerPaymentsAndDrawerTests.cs
│   │   │   ├── CustomersAndSalesUpgradeTests.cs
│   │   │   ├── DatabaseResetTests.cs
│   │   │   ├── DatabaseSeederTests.cs
│   │   │   ├── DateHandlingTests.cs
│   │   │   ├── DocumentNumberServiceTests.cs
│   │   │   ├── Elmahata.IntegrationTests.csproj
│   │   │   ├── ErrorHandlingTests.cs
│   │   │   ├── Group2GateTests.cs
│   │   │   ├── Group3GateTests.cs
│   │   │   ├── Group4GateTests.cs
│   │   │   ├── HealthTests.cs
│   │   │   ├── HttpCurrentUserTests.cs
│   │   │   ├── IdempotencyTests.cs
│   │   │   ├── ImportApplyEndpointsTests.cs
│   │   │   ├── ImportPreviewEndpointsTests.cs
│   │   │   ├── ImportTemplateEndpointTests.cs
│   │   │   ├── ImportTestBase.cs
│   │   │   ├── KebabCaseRouteTests.cs
│   │   │   ├── LoggingTests.cs
│   │   │   ├── LogSettingsTests.cs
│   │   │   ├── OwnerPasswordTests.cs
│   │   │   ├── PaymentMethodTests.cs
│   │   │   ├── PermissionServiceTests.cs
│   │   │   ├── PlatformQualityTests.cs
│   │   │   ├── PrintProfileLogoTests.cs
│   │   │   ├── PrintProfileTestBase.cs
│   │   │   ├── PrintProfileTests.cs
│   │   │   ├── ProductCodeTests.cs
│   │   │   ├── ProductImportApplyTests.cs
│   │   │   ├── ProductImportPreviewTests.cs
│   │   │   ├── ProductSheetReaderTests.cs
│   │   │   ├── ProductTests.cs
│   │   │   ├── ProductUnitServiceTests.cs
│   │   │   ├── PurchaseInvoiceTests.cs
│   │   │   ├── PurchaseReturnTests.cs
│   │   │   ├── RateLimitTests.cs
│   │   │   ├── RoleManagementTests.cs
│   │   │   ├── SaleCorrectionTests.cs
│   │   │   ├── SalePostingTests.cs
│   │   │   ├── SalesPersistenceTests.cs
│   │   │   ├── SaveConflictDetectorTests.cs
│   │   │   ├── SerialLockTests.cs
│   │   │   ├── SerialStockGuardTests.cs
│   │   │   ├── SerialUnitsConcurrencyTests.cs
│   │   │   ├── SerialUnitsEndpointsTests.cs
│   │   │   ├── SettingsTests.cs
│   │   │   ├── ShiftHolderTests.cs
│   │   │   ├── ShiftTestBase.cs
│   │   │   ├── ShiftTests.cs
│   │   │   ├── SoftDeletePersistenceTests.cs
│   │   │   ├── StartupTests.cs
│   │   │   ├── StockConcurrencyTests.cs
│   │   │   ├── StockCountConcurrencyTests.cs
│   │   │   ├── StockCountEndpointsTests.cs
│   │   │   ├── StockCountEntryTests.cs
│   │   │   ├── StockCountFreezeTests.cs
│   │   │   ├── StockCountGuardPersistenceTests.cs
│   │   │   ├── StockCountPostingConcurrencyTests.cs
│   │   │   ├── StockCountPostingEndpointsTests.cs
│   │   │   ├── StockCountPostingTests.cs
│   │   │   ├── StockCountServiceTests.cs
│   │   │   ├── StockCountTestBase.cs
│   │   │   ├── StockEndpointsTests.cs
│   │   │   ├── StockRowLockTests.cs
│   │   │   ├── StockServiceTests.cs
│   │   │   ├── SupplierPaymentAndAccountTests.cs
│   │   │   ├── SupplierReportTests.cs
│   │   │   ├── SupplierTests.cs
│   │   │   ├── TerminalPrinterTests.cs
│   │   │   ├── TerminalTests.cs
│   │   │   ├── TestDatabaseGuardTests.cs
│   │   │   ├── UserManagementTests.cs
│   │   │   ├── VariantAttributeTests.cs
│   │   │   └── VariantLabelDataTests.cs
│   │   └── Elmahata.UnitTests/
│   │       ├── Authorization/
│   │       │   └── PermissionCatalogTests.cs
│   │       ├── Common/
│   │       │   ├── CashAmountAttributeTests.cs
│   │       │   └── MillimetersAttributeTests.cs
│   │       ├── Domain/
│   │       │   ├── AttributesKeyTests.cs
│   │       │   ├── CustomerLedgerRulesTests.cs
│   │       │   ├── EgyptianNationalIdTests.cs
│   │       │   ├── EgyptianPhoneTests.cs
│   │       │   ├── LoginLockoutTests.cs
│   │       │   ├── MoneyTests.cs
│   │       │   ├── PasswordPolicyTests.cs
│   │       │   ├── PurchasingRulesTests.cs
│   │       │   ├── RefreshTokenTests.cs
│   │       │   ├── SaleCalculatorTests.cs
│   │       │   ├── SaleReturnCalculatorTests.cs
│   │       │   ├── SearchNormalizerTests.cs
│   │       │   ├── SerialNumberTests.cs
│   │       │   ├── ShiftTests.cs
│   │       │   ├── UserTests.cs
│   │       │   └── WeightedAverageCostTests.cs
│   │       ├── Fakes/
│   │       │   ├── FakeClock.cs
│   │       │   ├── FakeCurrentUser.cs
│   │       │   └── SuppressSaveInterceptor.cs
│   │       ├── Identity/
│   │       │   └── AccountUnlockTests.cs
│   │       ├── Numbering/
│   │       │   ├── DefaultDocumentSequencesTests.cs
│   │       │   └── DocumentNumberFormatTests.cs
│   │       ├── Persistence/
│   │       │   ├── AppDbContextModelTests.cs
│   │       │   ├── AppendOnlyTests.cs
│   │       │   ├── AuditInterceptorTests.cs
│   │       │   ├── CatalogModelTests.cs
│   │       │   ├── ConnectionStringPolicyTests.cs
│   │       │   ├── GuardInterceptorTests.cs
│   │       │   ├── SoftDeleteTests.cs
│   │       │   ├── StockCountGuardTests.cs
│   │       │   └── TestDbContext.cs
│   │       ├── Printing/
│   │       │   └── PrintLogoFileTests.cs
│   │       ├── Security/
│   │       │   ├── JwtSettingsValidatorTests.cs
│   │       │   ├── JwtTokenServiceTests.cs
│   │       │   ├── Pbkdf2PasswordHasherTests.cs
│   │       │   ├── PiiEncryptionTests.cs
│   │       │   ├── RefreshTokenGeneratorTests.cs
│   │       │   └── TemporaryPasswordGeneratorTests.cs
│   │       ├── Stock/
│   │       │   └── StockLockOrderTests.cs
│   │       ├── Time/
│   │       │   ├── BusinessCalendarTests.cs
│   │       │   └── SystemClockTests.cs
│   │       └── Elmahata.UnitTests.csproj
│   ├── Directory.Build.props
│   ├── Directory.Packages.props
│   └── Elmahata.sln
├── docs/
│   ├── adr/
│   │   ├── 0001-classic-sln.md
│   │   ├── 0002-application-depends-on-ef-core.md
│   │   ├── 0003-test-database.md
│   │   ├── 0004-manual-api-versioning.md
│   │   ├── 0005-stay-on-dotnet-8.md
│   │   ├── 0006-stock-concurrency-row-lock.md
│   │   └── 0007-lock-order-and-numbering.md
│   ├── deploy/
│   │   ├── sql/
│   │   │   ├── 00-group4-legacy-review.sql
│   │   │   └── 01-app-login.sql
│   │   ├── backup.ps1
│   │   ├── build-bundle.ps1
│   │   ├── ENV.md
│   │   ├── restore-test.ps1
│   │   └── RUNBOOK.md
│   ├── erd/
│   │   ├── ERD-01-Foundation.md
│   │   ├── ERD-02-Products-Inventory.md
│   │   ├── ERD-03-Suppliers-Purchasing.md
│   │   └── ERD-04-Customers-Sales.md
│   ├── plans/
│   │   ├── PLAN-01-Foundation.md
│   │   └── PLAN-04-Customers-Sales.md
│   ├── PROJECT-STATE.md
│   ├── PROJECT-STRUCTURE.md
│   └── v4.pdf
├── .editorconfig
├── .gitattributes
├── .gitignore
├── global.json
└── README.md
```

## 3. تفصيل الملفات ومكانها

### جذر المستودع

| الملف | الوصف |
| --- | --- |
| `.editorconfig` | قواعد التنسيق والتحليل (الـ Warnings أخطاء) |
| `.gitattributes` | قواعد نهايات الأسطر في Git |
| `.gitignore` | استبعاد الملفات (أسرار، bin وobj، مخرجات البناء) |
| `global.json` | تثبيت نسخة الـ SDK (8.0.421) |
| `README.md` | تعريف المشروع وطريقة البدء |

### `.config/`

| الملف | الوصف |
| --- | --- |
| `dotnet-tools.json` | أدوات dotnet المحلية (dotnet-ef 8.0.34) |

### `.github/workflows/`

| الملف | الوصف |
| --- | --- |
| `ci.yml` | خط CI: بناء واختبارات على حاوية SQL Server وفحص الأسرار |

### `backend/`

| الملف | الوصف |
| --- | --- |
| `Directory.Build.props` | إعدادات مشتركة لكل المشاريع (TreatWarningsAsErrors وغيرها) |
| `Directory.Packages.props` | إدارة إصدارات الباكدجات مركزياً (CPM) |
| `Elmahata.sln` | ملف الحل |

### `backend/src/Elmahata.API/`

| الملف | الوصف |
| --- | --- |
| `appsettings.Development.json` | إعدادات التطوير (بدون أسرار) |
| `appsettings.json` | الإعدادات الافتراضية (بدون أسرار) |
| `Elmahata.API.csproj` | مشروع Elmahata.API |
| `Program.cs` | نقطة بداية التطبيق وترتيب الـ Middleware |

### `backend/src/Elmahata.API/Activity/`

| الملف | الوصف |
| --- | --- |
| `ActivityRegistration.cs` | تسجيل خدمات سجل النشاط في DI |
| `HttpRequestOrigin.cs` | قراءة عنوان IP للطلب لسجل النشاط |

### `backend/src/Elmahata.API/Branches/`

| الملف | الوصف |
| --- | --- |
| `BranchRegistration.cs` | تسجيل خدمات الفروع |

### `backend/src/Elmahata.API/Catalog/`

| الملف | الوصف |
| --- | --- |
| `CatalogRegistration.cs` | تسجيل خدمات الكتالوج |

### `backend/src/Elmahata.API/Common/`

| الملف | الوصف |
| --- | --- |
| `ErrorResponses.cs` | تحويل Error إلى رد HTTP (ToResponse) |
| `KebabCaseParameterTransformer.cs` | تحويل أسماء المسارات إلى kebab-case |

### `backend/src/Elmahata.API/Controllers/`

| الملف | الوصف |
| --- | --- |
| `ActivityLogsController.cs` | سجل النشاط (للصاحب) |
| `ApiControllerBase.cs` | الأساس لكل الـ Controllers: المسار api/v1/[controller] |
| `AppController.cs` | معلومات الخادم والإصدار (GET app/info) |
| `AuthController.cs` | الدخول والتجديد والخروج وتغيير كلمة المرور وme |
| `BranchesController.cs` | إدارة الفروع |
| `BrandsController.cs` | إدارة العلامات التجارية |
| `CategoriesController.cs` | إدارة التصنيفات |
| `CodesController.cs` | أكواد المنتجات |
| `ImportsController.cs` | استيراد المنتجات من Excel |
| `PaymentMethodsController.cs` | إدارة طرق الدفع |
| `PermissionsController.cs` | عرض كتالوج الصلاحيات |
| `PrintProfilesController.cs` | قوالب الطباعة والشعار |
| `ProductsController.cs` | إدارة المنتجات |
| `PurchaseInvoicesController.cs` | فواتير الشراء وإلغاؤها |
| `PurchaseReturnsController.cs` | مرتجعات الشراء |
| `RolesController.cs` | إدارة الأدوار |
| `SerialUnitsController.cs` | الوحدات المسلسلة |
| `SettingsController.cs` | إعدادات المحل العامة وتجاوزات الفروع |
| `ShiftsController.cs` | فتح وإغلاق الورديات وعرضها |
| `StockController.cs` | عمليات المخزون وعرضه |
| `StockCountsController.cs` | الجرد |
| `SupplierAccountsController.cs` | كشف حساب المورد والتسويات اليدوية |
| `SupplierPaymentsController.cs` | دفعات الموردين وإبطالها |
| `SupplierReportsController.cs` | تقارير أرصدة الموردين والمشتريات |
| `SuppliersController.cs` | إدارة الموردين وكشف بطاقة الفرد البائع |
| `TerminalsController.cs` | أجهزة الكاشير وطابعاتها وإعداد الطباعة |
| `UsersController.cs` | إدارة الموظفين وصلاحياتهم |
| `VariantAttributesController.cs` | خصائص المتغيرات |
| `VariantsController.cs` | متغيرات المنتجات |

### `backend/src/Elmahata.API/Dates/`

| الملف | الوصف |
| --- | --- |
| `UtcDateRegistration.cs` | تسجيل معالجة التواريخ بـ UTC |
| `UtcDateTimeJsonConverter.cs` | قراءة وكتابة التواريخ في JSON بـ UTC |
| `UtcDateTimeModelBinder.cs` | قراءة التواريخ من Query بـ UTC |
| `UtcDateTimeModelBinderProvider.cs` | مزود الـ ModelBinder للتواريخ |
| `UtcDateTimeText.cs` | تحليل نص التاريخ ورفض الوقت بدون Z أو offset |

### `backend/src/Elmahata.API/Documentation/`

| الملف | الوصف |
| --- | --- |
| `ApiDocumentationRegistration.cs` | Swagger (في التطوير فقط) |

### `backend/src/Elmahata.API/Errors/`

| الملف | الوصف |
| --- | --- |
| `ApiProblem.cs` | شكل ProblemDetails الموحد للأخطاء |
| `CorrelationIdMiddleware.cs` | X-Correlation-Id لكل طلب |
| `ErrorHandlingRegistration.cs` | تسجيل معالجة الأخطاء |
| `GlobalExceptionHandler.cs` | معالج الاستثناءات بدون تفاصيل داخلية |
| `ProblemResult.cs` | نتيجة ProblemDetails |
| `StatusCodeProblems.cs` | ردود 401 و403 و404 بنفس الشكل الموحد |
| `ValidationResponses.cs` | ردود أخطاء التحقق برسائل عربية |

### `backend/src/Elmahata.API/Health/`

| الملف | الوصف |
| --- | --- |
| `DatabaseHealthCheck.cs` | فحص اتصال القاعدة |
| `HealthRegistration.cs` | تسجيل /health |
| `HealthResponse.cs` | رد /health (status وdatabase فقط) |

### `backend/src/Elmahata.API/Idempotency/`

| الملف | الوصف |
| --- | --- |
| `IdempotencyCleanupService.cs` | مهمة يومية لحذف المفاتيح المنتهية |
| `IdempotencyFilter.cs` | فلتر [Idempotent] لمنع تكرار العمليات |
| `IdempotencyRegistration.cs` | تسجيل خدمات منع التكرار |
| `IdempotentAttribute.cs` | Attribute [Idempotent] |

### `backend/src/Elmahata.API/Logging/`

| الملف | الوصف |
| --- | --- |
| `LoggingRegistration.cs` | ضبط Serilog (ملفات JSON يومية) |
| `LogSettings.cs` | إعدادات السجلات (Logs:\*) |
| `RequestLoggingMiddleware.cs` | سطر واحد لكل طلب بدون أسرار |

### `backend/src/Elmahata.API/Payments/`

| الملف | الوصف |
| --- | --- |
| `PaymentMethodRegistration.cs` | تسجيل خدمات طرق الدفع |

### `backend/src/Elmahata.API/Printing/`

| الملف | الوصف |
| --- | --- |
| `PrintProfileRegistration.cs` | تسجيل خدمات قوالب الطباعة وطابعات الأجهزة |

### `backend/src/Elmahata.API/Properties/`

| الملف | الوصف |
| --- | --- |
| `launchSettings.json` | عناوين التشغيل المحلي (5000 و5001) |

### `backend/src/Elmahata.API/Purchasing/`

| الملف | الوصف |
| --- | --- |
| `PurchasingRegistration.cs` | تسجيل خدمات فواتير الشراء والمرتجعات والدفعات والتقارير |

### `backend/src/Elmahata.API/Security/`

| الملف | الوصف |
| --- | --- |
| `AllowBeforePasswordChangeAttribute.cs` | يسمح بالـ endpoint أثناء كلمة المرور المؤقتة |
| `ClaimsPrincipalExtensions.cs` | قراءة المعرّفات من توكن الدخول |
| `CorsSettings.cs` | إعدادات CORS (Cors:\*) |
| `HasPermissionAttribute.cs` | Attribute [HasPermission("...")] |
| `HttpCurrentUser.cs` | المستخدم الحالي من الطلب |
| `JwtBearerOptionsSetup.cs` | إعداد التحقق من توكن JWT |
| `NetworkProtectionRegistration.cs` | CORS وRate limiting وForwardedHeaders وHSTS |
| `PasswordChangeGate.cs` | تقييد المستخدم بكلمة مرور مؤقتة |
| `PermissionAuthorization.cs` | معالج التحقق من الصلاحية |
| `PermissionPolicyProvider.cs` | سياسة لكل صلاحية ديناميكياً |
| `RateLimitPolicies.cs` | سياسات حدود الطلبات (دخول وتجديد وعام) |
| `RateLimitSettings.cs` | إعدادات حدود الطلبات (RateLimits:\*) |
| `RefreshCookie.cs` | Cookie التجديد للموقع (HttpOnly) |
| `SecurityHeadersMiddleware.cs` | ترويسات الأمان |
| `SecurityRegistration.cs` | تسجيل المصادقة والصلاحيات |

### `backend/src/Elmahata.API/Settings/`

| الملف | الوصف |
| --- | --- |
| `SettingsRegistration.cs` | تسجيل خدمات الإعدادات |

### `backend/src/Elmahata.API/Shifts/`

| الملف | الوصف |
| --- | --- |
| `ShiftRegistration.cs` | تسجيل خدمات الأجهزة والورديات |

### `backend/src/Elmahata.API/Stock/`

| الملف | الوصف |
| --- | --- |
| `StockRegistration.cs` | تسجيل خدمات المخزون |

### `backend/src/Elmahata.API/Suppliers/`

| الملف | الوصف |
| --- | --- |
| `SupplierRegistration.cs` | تسجيل خدمات الموردين وكشف الحساب ودفتر المورد |

### `backend/src/Elmahata.API/Users/`

| الملف | الوصف |
| --- | --- |
| `UserManagementRegistration.cs` | تسجيل خدمات الموظفين والأدوار |

### `backend/src/Elmahata.API/Versioning/`

| الملف | الوصف |
| --- | --- |
| `AllowAnyClientVersionAttribute.cs` | يعفي endpoint من فحص نسخة العميل |
| `AppInfoResponse.cs` | رد app/info |
| `ClientVersion.cs` | تحليل ومقارنة إصدار العميل |
| `ClientVersionGate.cs` | رفض العميل الأقدم (426) أو بدون إصدار (400) |
| `ClientVersionSettings.cs` | إعدادات Api:MinClientVersion |
| `ServerVersion.cs` | إصدار الخادم |
| `VersioningRegistration.cs` | تسجيل فحص الإصدار |

### `backend/src/Elmahata.Application/`

| الملف | الوصف |
| --- | --- |
| `Elmahata.Application.csproj` | مشروع Elmahata.Application |

### `backend/src/Elmahata.Application/Abstractions/`

| الملف | الوصف |
| --- | --- |
| `AccessToken.cs` | توكن الدخول ومدة صلاحيته |
| `IActivityLogger.cs` | واجهة تسجيل النشاط |
| `IAppDbContext.cs` | واجهة قاعدة البيانات للتطبيق |
| `IBusinessCalendar.cs` | يوم العمل بتوقيت القاهرة |
| `IBusinessCalendarProvider.cs` | واجهة توفير تقويم العمل |
| `IClock.cs` | الوقت (المصدر الوحيد للوقت) |
| `ICurrentUser.cs` | المستخدم الحالي والفرع وصلاحية كل الفروع |
| `IDatabasePing.cs` | فحص اتصال القاعدة |
| `IPasswordHasher.cs` | تشفير كلمات المرور |
| `IPiiProtector.cs` | واجهة تشفير البيانات الحساسة وبصمتها |
| `IRefreshTokenGenerator.cs` | توليد Refresh token |
| `IRequestOrigin.cs` | مصدر الطلب (IP) |
| `ISaveConflictDetector.cs` | كشف تعارض الحفظ والقيم المكررة |
| `ISerialLock.cs` | واجهة قفل الأرقام المسلسلة |
| `IStockRowLock.cs` | واجهة قفل صفوف المخزون |
| `ISupplierBalanceLock.cs` | واجهة قفل رصيد المورد للفرع |
| `ITemporaryPasswordGenerator.cs` | توليد كلمة مرور مؤقتة |
| `ITokenService.cs` | إصدار توكن الدخول |
| `IUserLock.cs` | قفل صف المستخدم |
| `UtcRange.cs` | نطاق تاريخ بـ UTC |

### `backend/src/Elmahata.Application/Activity/`

| الملف | الوصف |
| --- | --- |
| `ActivityActions.cs` | أسماء إجراءات سجل النشاط |
| `ActivityActor.cs` | منفذ العملية (مستخدم وفرع) |
| `ActivityEntityTypes.cs` | أنواع الكيانات في سجل النشاط |
| `ActivityEntry.cs` | سجل نشاط قبل الحفظ |
| `ActivityLogger.cs` | تسجيل النشاط مع العملية نفسها |
| `ActivityLogItem.cs` | عنصر سجل النشاط في الرد |
| `ActivityLogQuery.cs` | فلاتر قائمة سجل النشاط |
| `ActivityLogService.cs` | عرض سجل النشاط |
| `ActivityValues.cs` | تحويل القيم إلى JSON وحجب الأسرار |

### `backend/src/Elmahata.Application/Authentication/`

| الملف | الوصف |
| --- | --- |
| `AuthErrors.cs` | أخطاء المصادقة |
| `AuthRequests.cs` | طلبات المصادقة |
| `AuthResponse.cs` | رد الدخول والتجديد |
| `AuthService.cs` | الدخول والتجديد والخروج وتغيير كلمة المرور |
| `AuthTokens.cs` | زوج التوكنات |
| `AuthUser.cs` | المستخدم في ردود المصادقة |
| `ClientInfo.cs` | معلومات الجهاز وعنوان IP |
| `ProfileService.cs` | بيانات المستخدم الحالي مع صلاحياته |
| `SessionSettings.cs` | مدة الجلسة (Jwt:RefreshTokenDays) |
| `UnknownUserPasswordHash.cs` | تجانس زمن الرد لمستخدم غير موجود |
| `UserProfile.cs` | ملف المستخدم مع الصلاحيات |

### `backend/src/Elmahata.Application/Authorization/`

| الملف | الوصف |
| --- | --- |
| `PermissionCatalog.cs` | كتالوج الصلاحيات (140 صلاحية، المصدر الوحيد) |
| `PermissionDefinition.cs` | تعريف صلاحية |
| `PermissionListItem.cs` | صلاحية في قائمة العرض |
| `PermissionListService.cs` | عرض الصلاحيات |
| `PermissionService.cs` | حساب الصلاحيات الفعلية للمستخدم |
| `SystemRoles.cs` | أدوار النظام (Owner وCashier) |
| `UserAccess.cs` | صلاحيات المستخدم المحسوبة |

### `backend/src/Elmahata.Application/Branches/`

| الملف | الوصف |
| --- | --- |
| `BranchDetails.cs` | تفاصيل الفروع في الردود |
| `BranchErrors.cs` | أخطاء الفروع |
| `BranchReader.cs` | قراءة الفروع |
| `BranchRequests.cs` | طلبات الفروع |
| `BranchService.cs` | منطق الفروع |
| `BranchSnapshot.cs` | لقطة الفروع لسجل النشاط |

### `backend/src/Elmahata.Application/Catalog/`

| الملف | الوصف |
| --- | --- |
| `BrandDetails.cs` | تفاصيل العلامات التجارية في الردود |
| `BrandErrors.cs` | أخطاء العلامات التجارية |
| `BrandReader.cs` | قراءة العلامات التجارية |
| `BrandRequests.cs` | طلبات العلامات التجارية |
| `BrandService.cs` | منطق العلامات التجارية |
| `BrandSnapshot.cs` | لقطة العلامات التجارية لسجل النشاط |
| `CatalogAccess.cs` | صلاحيات الوصول داخل الكتالوج |
| `CategoryDetails.cs` | تفاصيل التصنيفات في الردود |
| `CategoryErrors.cs` | أخطاء التصنيفات |
| `CategoryReader.cs` | قراءة التصنيفات |
| `CategoryRequests.cs` | طلبات التصنيفات |
| `CategoryService.cs` | منطق التصنيفات |
| `CategorySnapshot.cs` | لقطة التصنيفات لسجل النشاط |
| `ProductCodeDetails.cs` | تفاصيل أكواد المنتجات في الردود |
| `ProductCodeErrors.cs` | أخطاء أكواد المنتجات |
| `ProductCodeRequests.cs` | طلبات أكواد المنتجات |
| `ProductCodeService.cs` | منطق أكواد المنتجات |
| `ProductDetails.cs` | تفاصيل المنتجات في الردود |
| `ProductErrors.cs` | أخطاء المنتجات |
| `ProductNaming.cs` | تسمية المنتجات |
| `ProductReader.cs` | قراءة المنتجات |
| `ProductRequests.cs` | طلبات المنتجات |
| `ProductService.cs` | منطق المنتجات |
| `ProductSnapshot.cs` | لقطة المنتجات لسجل النشاط |
| `VariantAttributeDetails.cs` | تفاصيل خصائص المتغيرات في الردود |
| `VariantAttributeErrors.cs` | أخطاء خصائص المتغيرات |
| `VariantAttributeReader.cs` | قراءة خصائص المتغيرات |
| `VariantAttributeRequests.cs` | طلبات خصائص المتغيرات |
| `VariantAttributeService.cs` | منطق خصائص المتغيرات |
| `VariantAttributeSnapshot.cs` | لقطة خصائص المتغيرات لسجل النشاط |
| `VariantLabelReader.cs` | قراءة بيانات ملصقات المتغيرات |
| `VariantLookupReader.cs` | البحث عن المتغيرات |
| `VariantNamer.cs` | تكوين أسماء المتغيرات |

### `backend/src/Elmahata.Application/Common/`

| الملف | الوصف |
| --- | --- |
| `CashAmountAttribute.cs` | تحقق مبلغ نقدي (0 إلى مليار بخانتين) |
| `Error.cs` | خطأ العملية |
| `ErrorCodes.cs` | أكواد الأخطاء |
| `ErrorType.cs` | أنواع الأخطاء |
| `MillimetersAttribute.cs` | تحقق مقاس بالمليمتر |
| `PagedResult.cs` | نتيجة بصفحات |
| `Result.cs` | نتيجة عملية بدون قيمة |
| `ResultOfT.cs` | نتيجة عملية مع قيمة |
| `ValidationMessages.cs` | رسائل التحقق العربية |

### `backend/src/Elmahata.Application/Idempotency/`

| الملف | الوصف |
| --- | --- |
| `IdempotencyDecision.cs` | قرار منع التكرار |
| `IdempotencyOutcome.cs` | نتيجة فحص المفتاح |
| `IdempotencyService.cs` | حفظ المفاتيح وفحصها (7 أيام) |
| `IdempotentRequest.cs` | بيانات الطلب المحمي |
| `StoredResponse.cs` | الرد المحفوظ |

### `backend/src/Elmahata.Application/Imports/`

| الملف | الوصف |
| --- | --- |
| `IFileHasher.cs` | واجهة حساب بصمة الملف |
| `ImportErrors.cs` | أخطاء الاستيراد |
| `ImportModels.cs` | نماذج بيانات الاستيراد |
| `ImportPlan.cs` | خطة الاستيراد |
| `ImportReader.cs` | قراءة الاستيراد |
| `ProductImportApplyService.cs` | تنفيذ استيراد المنتجات |
| `ProductImportPlanner.cs` | إعداد خطة استيراد المنتجات |
| `ProductImportPreviewService.cs` | معاينة استيراد المنتجات |
| `ProductSheet.cs` | نموذج ملف المنتجات |

### `backend/src/Elmahata.Application/Numbering/`

| الملف | الوصف |
| --- | --- |
| `DefaultDocumentSequences.cs` | تسلسلات الترقيم الافتراضية لكل فرع |
| `DocumentNumber.cs` | الرقم الصادر مع نصه |
| `DocumentNumberFormat.cs` | صيغة الرقم (S-000001) |
| `IDocumentNumberService.cs` | واجهة إصدار الرقم التالي |

### `backend/src/Elmahata.Application/Payments/`

| الملف | الوصف |
| --- | --- |
| `PaymentMethodDetails.cs` | تفاصيل PaymentMethod |
| `PaymentMethodErrors.cs` | أخطاء PaymentMethod |
| `PaymentMethodReader.cs` | قراءة PaymentMethod |
| `PaymentMethodRequests.cs` | طلبات PaymentMethod |
| `PaymentMethodService.cs` | منطق PaymentMethod |
| `PaymentMethodSnapshot.cs` | ملف PaymentMethodSnapshot.cs |

### `backend/src/Elmahata.Application/Printing/`

| الملف | الوصف |
| --- | --- |
| `DefaultPrintProfiles.cs` | قالبا الطباعة الافتراضيان |
| `PrintLogoFile.cs` | فحص ملف الشعار (النوع والحجم) |
| `PrintProfileDetails.cs` | تفاصيل قوالب الطباعة في الردود |
| `PrintProfileErrors.cs` | أخطاء قوالب الطباعة |
| `PrintProfileListQuery.cs` | فلاتر قائمة قوالب الطباعة |
| `PrintProfileMapping.cs` | تحويل قوالب الطباعة للردود |
| `PrintProfileReader.cs` | قراءة قوالب الطباعة |
| `PrintProfileRequests.cs` | طلبات قوالب الطباعة |
| `PrintProfileService.cs` | منطق قوالب الطباعة |
| `TerminalPrinterDetails.cs` | تفاصيل طابعات الأجهزة في الردود |
| `TerminalPrinterErrors.cs` | أخطاء طابعات الأجهزة |
| `TerminalPrinterReader.cs` | قراءة طابعات الأجهزة |
| `TerminalPrinterRequests.cs` | طلبات طابعات الأجهزة |
| `TerminalPrinterService.cs` | منطق طابعات الأجهزة |

### `backend/src/Elmahata.Application/Purchasing/`

| الملف | الوصف |
| --- | --- |
| `PurchaseInvoiceErrors.cs` | أخطاء فواتير الشراء |
| `PurchaseInvoiceModels.cs` | نماذج وطلبات وردود فواتير الشراء |
| `PurchaseInvoiceReader.cs` | قراءة فواتير الشراء |
| `PurchaseInvoiceService.cs` | إنشاء وإلغاء فواتير الشراء بترتيب أقفال ADR-0007 |
| `PurchaseReturnErrors.cs` | أخطاء مرتجعات الشراء |
| `PurchaseReturnModels.cs` | نماذج وطلبات وردود مرتجعات الشراء |
| `PurchaseReturnReader.cs` | قراءة مرتجعات الشراء |
| `PurchaseReturnService.cs` | إنشاء مرتجعات الشراء بترتيب أقفال ADR-0007 |
| `SupplierPaymentErrors.cs` | أخطاء دفعات الموردين |
| `SupplierPaymentModels.cs` | نماذج وطلبات وردود دفعات الموردين |
| `SupplierPaymentReader.cs` | قراءة دفعات الموردين |
| `SupplierPaymentService.cs` | تسجيل وإبطال دفعات الموردين |
| `SupplierReportModels.cs` | نماذج تقارير أرصدة الموردين والمشتريات |
| `SupplierReportReader.cs` | قراءة تقارير أرصدة الموردين والمشتريات |

### `backend/src/Elmahata.Application/Roles/`

| الملف | الوصف |
| --- | --- |
| `RoleErrors.cs` | أخطاء الأدوار |
| `RoleReader.cs` | قراءة الأدوار |
| `RoleRequests.cs` | طلبات الأدوار |
| `RoleResponses.cs` | ردود الأدوار |
| `RoleService.cs` | منطق الأدوار |
| `RoleSnapshot.cs` | لقطة الأدوار لسجل النشاط |

### `backend/src/Elmahata.Application/Security/`

| الملف | الوصف |
| --- | --- |
| `TokenClaims.cs` | أسماء Claims التوكن |

### `backend/src/Elmahata.Application/Settings/`

| الملف | الوصف |
| --- | --- |
| `DefaultSettings.cs` | قيم الإعدادات الافتراضية |
| `SettingKeys.cs` | مفاتيح الإعدادات المسموحة |
| `SettingNormalizer.cs` | تنظيف قيم الإعدادات والتحقق منها |
| `SettingsDetails.cs` | تفاصيل الإعدادات في الردود |
| `SettingsErrors.cs` | أخطاء الإعدادات |
| `SettingsReader.cs` | قراءة الإعدادات (فرع ثم عام ثم افتراضي) |
| `SettingsRequests.cs` | طلبات الإعدادات |
| `SettingsService.cs` | تعديل الإعدادات (كله أو لا شيء) |

### `backend/src/Elmahata.Application/Shifts/`

| الملف | الوصف |
| --- | --- |
| `IShiftCashCalculator.cs` | حاسب النقدية المتوقعة للوردية |
| `OpeningShiftCashCalculator.cs` | حاسب مؤقت (المتوقع = رصيد الفتح) |
| `ShiftCloseAttempt.cs` | محاولة إغلاق وردية للسجل |
| `ShiftCount.cs` | مجموع الورديات |
| `ShiftDetails.cs` | تفاصيل الورديات في الردود |
| `ShiftErrors.cs` | أخطاء الورديات |
| `ShiftListItem.cs` | عنصر الورديات في القوائم |
| `ShiftListQuery.cs` | فلاتر قائمة الورديات |
| `ShiftReader.cs` | قراءة الورديات |
| `ShiftRequests.cs` | طلبات الورديات |
| `ShiftService.cs` | منطق الورديات |

### `backend/src/Elmahata.Application/Stock/`

| الملف | الوصف |
| --- | --- |
| `IProductUnitService.cs` | واجهة خدمة الوحدات المسلسلة |
| `IStockService.cs` | واجهة خدمة المخزون |
| `ProductUnitDetails.cs` | تفاصيل وحدات المنتجات المسلسلة في الردود |
| `ProductUnitErrors.cs` | أخطاء وحدات المنتجات المسلسلة |
| `ProductUnitOperationService.cs` | العمليات على الوحدات المسلسلة |
| `ProductUnitQueries.cs` | استعلامات الوحدات المسلسلة |
| `ProductUnitReader.cs` | قراءة وحدات المنتجات المسلسلة |
| `ProductUnitRequests.cs` | طلبات وحدات المنتجات المسلسلة |
| `ProductUnitService.cs` | منطق وحدات المنتجات المسلسلة |
| `StockBranchResolver.cs` | تحديد فرع عملية المخزون |
| `StockCountEntryService.cs` | إدخال كميات الجرد |
| `StockCountErrors.cs` | أخطاء الجرد |
| `StockCountItems.cs` | بنود الجرد |
| `StockCountPostingService.cs` | ترحيل الجرد |
| `StockCountReader.cs` | قراءة الجرد |
| `StockCountRequests.cs` | طلبات الجرد |
| `StockCountService.cs` | منطق الجرد |
| `StockDetails.cs` | تفاصيل المخزون في الردود |
| `StockErrors.cs` | أخطاء المخزون |
| `StockLockOrder.cs` | ترتيب أقفال المخزون |
| `StockLockTarget.cs` | الصف المطلوب قفله |
| `StockOperationRequests.cs` | طلبات عمليات المخزون |
| `StockOperationService.cs` | تنفيذ عمليات المخزون |
| `StockQueries.cs` | استعلامات المخزون |
| `StockReader.cs` | قراءة المخزون |
| `StockRequests.cs` | طلبات المخزون |
| `StockService.cs` | منطق المخزون |

### `backend/src/Elmahata.Application/Suppliers/`

| الملف | الوصف |
| --- | --- |
| `SupplierAccountModels.cs` | نماذج كشف الحساب والتسويات اليدوية |
| `SupplierAccountReader.cs` | قراءة كشف حساب المورد للفرع |
| `SupplierAccountService.cs` | تسجيل التسويات اليدوية والرصيد الافتتاحي |
| `SupplierErrors.cs` | أخطاء Supplier |
| `SupplierIdentityImageFile.cs` | ملف SupplierIdentityImageFile.cs |
| `SupplierLedgerWriter.cs` | كاتب دفتر المورد وتحديث رصيد الفرع تحت القفل |
| `SupplierModels.cs` | نماذج Supplier |
| `SupplierReader.cs` | قراءة Supplier |
| `SupplierService.cs` | منطق Supplier |

### `backend/src/Elmahata.Application/Terminals/`

| الملف | الوصف |
| --- | --- |
| `TerminalDetails.cs` | تفاصيل الأجهزة في الردود |
| `TerminalErrors.cs` | أخطاء الأجهزة |
| `TerminalReader.cs` | قراءة الأجهزة |
| `TerminalRequests.cs` | طلبات الأجهزة |
| `TerminalService.cs` | منطق الأجهزة |
| `TerminalSnapshot.cs` | لقطة الأجهزة لسجل النشاط |

### `backend/src/Elmahata.Application/Time/`

| الملف | الوصف |
| --- | --- |
| `BusinessCalendar.cs` | يوم العمل بتوقيت القاهرة، والأسبوع يبدأ السبت |
| `BusinessCalendarProvider.cs` | توفير تقويم العمل |

### `backend/src/Elmahata.Application/Users/`

| الملف | الوصف |
| --- | --- |
| `UserErrors.cs` | أخطاء المستخدمين |
| `UserListQuery.cs` | فلاتر قائمة المستخدمين |
| `UserReader.cs` | قراءة المستخدمين |
| `UserRequests.cs` | طلبات المستخدمين |
| `UserResponses.cs` | ردود المستخدمين |
| `UserService.cs` | منطق المستخدمين |
| `UserSnapshot.cs` | لقطة المستخدمين لسجل النشاط |

### `backend/src/Elmahata.Domain/`

| الملف | الوصف |
| --- | --- |
| `Elmahata.Domain.csproj` | مشروع Elmahata.Domain |

### `backend/src/Elmahata.Domain/Activity/`

| الملف | الوصف |
| --- | --- |
| `ActivityLog.cs` | كيان سجل النشاط |

### `backend/src/Elmahata.Domain/Branches/`

| الملف | الوصف |
| --- | --- |
| `Branch.cs` | كيان الفرع |

### `backend/src/Elmahata.Domain/Catalog/`

| الملف | الوصف |
| --- | --- |
| `AttributesKey.cs` | مفتاح تركيبة خصائص المتغير |
| `Brand.cs` | كيان العلامة التجارية |
| `CatalogEnums.cs` | Enums الكتالوج |
| `Category.cs` | كيان التصنيف |
| `Product.cs` | كيان المنتج |
| `ProductCode.cs` | كيان كود المنتج |
| `ProductOption.cs` | كيان خيار المنتج |
| `ProductVariant.cs` | كيان متغير المنتج |
| `ProductVariantValue.cs` | قيمة خاصية لمتغير |
| `SearchNormalizer.cs` | توحيد نص البحث |
| `VariantAttribute.cs` | كيان خاصية المتغير |
| `VariantAttributeValue.cs` | قيمة خاصية المتغير |

### `backend/src/Elmahata.Domain/Common/`

| الملف | الوصف |
| --- | --- |
| `AuditableEntity.cs` | أعمدة التتبع الأربعة |
| `IAppendOnly.cs` | علامة السجلات التي لا تُعدَّل ولا تُحذف |
| `IBranchOwned.cs` | علامة عزل الفرع |
| `ISoftDelete.cs` | علامة الحذف المنطقي |
| `Money.cs` | قيمة مالية وتقريبها |

### `backend/src/Elmahata.Domain/Customers/`

| الملف | الوصف |
| --- | --- |
| `CustomerAccount.cs` | حساب عميل الموقع |
| `CustomerPasswordReset.cs` | استعادة كلمة مرور العميل |

### `backend/src/Elmahata.Domain/Idempotency/`

| الملف | الوصف |
| --- | --- |
| `IdempotencyKey.cs` | كيان مفتاح منع التكرار |

### `backend/src/Elmahata.Domain/Identity/`

| الملف | الوصف |
| --- | --- |
| `IdentityEnums.cs` | Enums الهوية (نوع المستخدم ونطاق الدور وغيرها) |
| `LockoutPolicy.cs` | قفل الحساب بعد 5 محاولات |
| `LoginAccount.cs` | حساب الدخول المشترك |
| `PasswordPolicy.cs` | سياسة كلمة المرور |
| `PasswordViolation.cs` | مخالفات كلمة المرور |
| `Permission.cs` | كيان الصلاحية |
| `RefreshToken.cs` | كيان جلسة التجديد |
| `Role.cs` | كيان الدور |
| `RolePermission.cs` | صلاحيات الدور |
| `User.cs` | كيان المستخدم |
| `UserPermission.cs` | تخصيص صلاحية لمستخدم (Allow/Deny) |
| `UserRole.cs` | أدوار المستخدم |

### `backend/src/Elmahata.Domain/Imports/`

| الملف | الوصف |
| --- | --- |
| `ImportBatch.cs` | كيان دفعة الاستيراد |

### `backend/src/Elmahata.Domain/Inventory/`

| الملف | الوصف |
| --- | --- |
| `InventoryEnums.cs` | Enums المخزون |
| `ProductUnit.cs` | كيان الوحدة المسلسلة |
| `SerialNumber.cs` | الرقم المسلسل |
| `StockCount.cs` | كيان الجرد |
| `StockCountLine.cs` | سطر الجرد |
| `StockCountUnit.cs` | وحدة مسلسلة في الجرد |
| `StockLevel.cs` | رصيد المخزون |
| `StockMovement.cs` | حركة المخزون |
| `StorageLevel.cs` | مستوى التخزين |
| `VariantBranchCost.cs` | تكلفة المتغير في الفرع |
| `VariantCost.cs` | تكلفة المتغير |
| `WeightedAverageCost.cs` | حساب متوسط التكلفة المرجح |

### `backend/src/Elmahata.Domain/Numbering/`

| الملف | الوصف |
| --- | --- |
| `DocumentSequence.cs` | كيان تسلسل الترقيم |
| `DocumentType.cs` | أنواع المستندات |

### `backend/src/Elmahata.Domain/Payments/`

| الملف | الوصف |
| --- | --- |
| `PaymentMethod.cs` | كيان طريقة الدفع |
| `PaymentMethodKind.cs` | ملف PaymentMethodKind.cs |

### `backend/src/Elmahata.Domain/Printing/`

| الملف | الوصف |
| --- | --- |
| `BarcodeLabelSettings.cs` | تفاصيل ملصق الباركود |
| `PrintingEnums.cs` | Enums الطباعة |
| `PrintProfile.cs` | كيان قالب الطباعة |
| `ReceiptSettings.cs` | تفاصيل الإيصال |
| `TerminalPrinter.cs` | طابعة جهاز كاشير |

### `backend/src/Elmahata.Domain/Purchasing/`

| الملف | الوصف |
| --- | --- |
| `PurchaseCalculator.cs` | حسابات إجمالي البنود والفاتورة والكمية القابلة للإرجاع |
| `PurchaseInvoice.cs` | كيان فاتورة الشراء |
| `PurchaseInvoiceLine.cs` | بند فاتورة الشراء |
| `PurchaseReturn.cs` | كيان مرتجع الشراء |
| `PurchaseReturnLine.cs` | بند مرتجع الشراء |
| `PurchaseReturnUnit.cs` | وحدة مسلسلة في مرتجع شراء |
| `PurchasingEnums.cs` | Enums المشتريات ودفعات الموردين |
| `SupplierPayment.cs` | كيان سند دفع أو استرداد مورد |

### `backend/src/Elmahata.Domain/Settings/`

| الملف | الوصف |
| --- | --- |
| `AppSetting.cs` | كيان الإعداد |

### `backend/src/Elmahata.Domain/Shifts/`

| الملف | الوصف |
| --- | --- |
| `Shift.cs` | كيان الوردية |
| `ShiftStatus.cs` | حالة الوردية |

### `backend/src/Elmahata.Domain/Suppliers/`

| الملف | الوصف |
| --- | --- |
| `EgyptianNationalId.cs` | التحقق من الرقم القومي المصري وتطبيعه |
| `Supplier.cs` | كيان المورد (شركة أو فرد) |
| `SupplierBranchBalance.cs` | رصيد المورد على مستوى الفرع |
| `SupplierEntry.cs` | سطر دفتر المورد (للإضافة فقط) |
| `SupplierEnums.cs` | Enums الموردين ودفتر المورد |
| `SupplierIdentity.cs` | ملف SupplierIdentity.cs |
| `SupplierLedgerRules.cs` | قواعد إشارات وحساب رصيد دفتر المورد |

### `backend/src/Elmahata.Domain/Terminals/`

| الملف | الوصف |
| --- | --- |
| `Terminal.cs` | كيان جهاز الكاشير |

### `backend/src/Elmahata.Infrastructure/`

| الملف | الوصف |
| --- | --- |
| `DatabaseInitialization.cs` | ترحيل القاعدة (في التطوير) وتشغيل الـ Seeder عند الإقلاع |
| `DependencyInjection.cs` | تسجيل خدمات البنية التحتية |
| `Elmahata.Infrastructure.csproj` | مشروع Elmahata.Infrastructure |

### `backend/src/Elmahata.Infrastructure/Imports/`

| الملف | الوصف |
| --- | --- |
| `ClosedXmlProductSheetReader.cs` | قراءة ملف المنتجات بـ ClosedXML |
| `ClosedXmlProductSheetTemplate.cs` | توليد قالب Excel للمنتجات |
| `Sha256FileHasher.cs` | بصمة الملف SHA-256 |

### `backend/src/Elmahata.Infrastructure/Numbering/`

| الملف | الوصف |
| --- | --- |
| `DocumentNumberService.cs` | إصدار الرقم بـ UPDATE ... OUTPUT داخل المعاملة |

### `backend/src/Elmahata.Infrastructure/Persistence/`

| الملف | الوصف |
| --- | --- |
| `AppDbContext.cs` | سياق القاعدة وفلاتر الفروع |
| `ConnectionStringPolicy.cs` | حارس يرفض MARS |
| `DatabasePing.cs` | تنفيذ فحص اتصال القاعدة |
| `DesignTimeDbContextFactory.cs` | مصنع السياق لأوامر dotnet ef |
| `SaveConflictDetector.cs` | كشف تعارض التزامن والقيم المكررة (409) |
| `SerialLock.cs` | تنفيذ قفل الأرقام المسلسلة |
| `StockRowLock.cs` | تنفيذ قفل صفوف المخزون |
| `SupplierBalanceLock.cs` | تنفيذ قفل رصيد المورد في SQL Server |
| `UserRowLock.cs` | قفل صف المستخدم داخل المعاملة |

### `backend/src/Elmahata.Infrastructure/Persistence/Configurations/`

| الملف | الوصف |
| --- | --- |
| `AuditConfigurations.cs` | إعداد جداول السجل ومفاتيح منع التكرار |
| `CatalogConfigurations.cs` | إعداد جداول الكتالوج |
| `CustomerConfigurations.cs` | إعداد جداول حسابات العملاء |
| `IdentityConfigurations.cs` | إعداد جداول الهوية والصلاحيات |
| `ImportConfigurations.cs` | إعداد جداول الاستيراد |
| `InventoryConfigurations.cs` | إعداد جداول المخزون |
| `OperationsConfigurations.cs` | إعداد الأجهزة والورديات |
| `OrganizationConfigurations.cs` | إعداد الفروع والإعدادات والترقيم |
| `PrintingConfigurations.cs` | إعداد جداول الطباعة |
| `PurchasingConfigurations.cs` | إعداد جداول Purchasing |
| `SignInColumns.cs` | أعمدة الدخول المشتركة |
| `SuppliersConfigurations.cs` | إعداد جداول Suppliers |

### `backend/src/Elmahata.Infrastructure/Persistence/Interceptors/`

| الملف | الوصف |
| --- | --- |
| `AppendOnlyGuard.cs` | منع تعديل أو حذف سجل النشاط |
| `AuditInterceptor.cs` | ملء أعمدة التتبع والفرع تلقائياً |
| `ChangeInspectionInterceptor.cs` | فحص التغييرات قبل الحفظ |
| `ClosedShiftGuard.cs` | منع تعديل الوردية المغلقة |
| `ClosedStockCountGuard.cs` | منع تعديل الجرد المغلق |

### `backend/src/Elmahata.Infrastructure/Persistence/Migrations/`

| الملف | الوصف |
| --- | --- |
| `20261128203941_InitialFoundation.cs` | Migration: الجداول الأولية |
| `20261128203941_InitialFoundation.Designer.cs` | بيانات Migration (تُولَّد تلقائياً) |
| `20261130044424_ActivityLogForeignKeys.cs` | Migration: مفاتيح سجل النشاط الأجنبية |
| `20261130044424_ActivityLogForeignKeys.Designer.cs` | بيانات Migration (تُولَّد تلقائياً) |
| `20261201183716_AddShiftListIndexes.cs` | Migration: فهارس قائمة الورديات |
| `20261201183716_AddShiftListIndexes.Designer.cs` | بيانات Migration (تُولَّد تلقائياً) |
| `20261202132400_AddPrintProfileNameIndex.cs` | Migration: فريد اسم القالب |
| `20261202132400_AddPrintProfileNameIndex.Designer.cs` | بيانات Migration (تُولَّد تلقائياً) |
| `20261205135730_AddCatalogAndInventory.cs` | Migration: جداول الكتالوج والمخزون |
| `20261205135730_AddCatalogAndInventory.Designer.cs` | بيانات Migration (تُولَّد تلقائياً) |
| `20261211112241_AddSuppliersAndPurchasing.cs` | Migration: AddSuppliersAndPurchasing |
| `20261211112241_AddSuppliersAndPurchasing.Designer.cs` | بيانات Migration (تُولَّد تلقائياً) |
| `AppDbContextModelSnapshot.cs` | لقطة النموذج الحالية (تُولَّد تلقائياً) |

### `backend/src/Elmahata.Infrastructure/Persistence/Seeding/`

| الملف | الوصف |
| --- | --- |
| `DatabaseSeeder.cs` | بيانات البداية: الفرع والصلاحيات والأدوار والإعدادات والصاحب |

### `backend/src/Elmahata.Infrastructure/Security/`

| الملف | الوصف |
| --- | --- |
| `AesGcmPiiProtector.cs` | تشفير AES-256-GCM وبصمة HMAC-SHA256 للبيانات الحساسة |
| `JwtSettings.cs` | إعدادات Jwt:\* |
| `JwtSettingsValidator.cs` | فحص إعدادات Jwt عند الإقلاع |
| `JwtTokenService.cs` | إصدار توكن HS256 |
| `Pbkdf2PasswordHasher.cs` | تشفير PBKDF2 |
| `PiiEncryptionSettings.cs` | إعدادات PiiEncryption |
| `PiiEncryptionSettingsValidator.cs` | فحص إعدادات PiiEncryptionSettings |
| `RefreshTokenGenerator.cs` | توليد Refresh token عشوائي وحفظ SHA-256 |
| `TemporaryPasswordGenerator.cs` | توليد كلمة مرور مؤقتة (12 حرفاً) |

### `backend/src/Elmahata.Infrastructure/Time/`

| الملف | الوصف |
| --- | --- |
| `SystemClock.cs` | تنفيذ الوقت (المكان الوحيد لقراءة الوقت) |

### `backend/tests/Elmahata.ArchitectureTests/`

| الملف | الوصف |
| --- | --- |
| `CodingRuleTests.cs` | اختبارات قواعد الكود: الوقت في SystemClock فقط، والتقريب في Money فقط، وغيرها |
| `ControllerConventionTests.cs` | اختبارات قواعد الـ Controllers (الأساس والمسارات والاعتماديات) |
| `Elmahata.ArchitectureTests.csproj` | مشروع Elmahata.ArchitectureTests |
| `LayerDependencyTests.cs` | اختبارات منع كسر اعتماديات الطبقات |
| `NamespaceTests.cs` | اختبارات كل نوع في Namespace مشروعه |
| `ValidationMessageTests.cs` | اختبارات رسائل التحقق بالعربية |

### `backend/tests/Elmahata.ArchitectureTests/Support/`

| الملف | الوصف |
| --- | --- |
| `CallScanner.cs` | ماسح استدعاءات للقواعد المعمارية |
| `Layers.cs` | تعريف الطبقات |

### `backend/tests/Elmahata.IntegrationTests/`

| الملف | الوصف |
| --- | --- |
| `ActivityLogTests.cs` | اختبارات عرض سجل النشاط وفلاتره |
| `ActivityRecordingTests.cs` | اختبارات تسجيل النشاط (الدخول والقفل وكلمة المرور) |
| `ApiDocumentationTests.cs` | اختبارات Swagger |
| `AuditPersistenceTests.cs` | اختبارات أعمدة التتبع والحراس على قاعدة حقيقية |
| `AuthEndpointsTests.cs` | اختبارات endpoints المصادقة |
| `AuthorizationTests.cs` | اختبارات الصلاحيات على الـ endpoints |
| `AuthServiceTests.cs` | اختبارات خدمة المصادقة |
| `BranchIsolationTests.cs` | اختبارات عزل الفروع (الاختبارات الأصلية) |
| `BranchSeparationTests.cs` | اختبارات عزل الفروع: كاشير فرع لا يرى فرعاً آخر والصاحب يرى الكل |
| `BranchTests.cs` | اختبارات إدارة الفروع |
| `BrandTests.cs` | اختبارات Brand |
| `BrowserSecurityTests.cs` | اختبارات ترويسات الأمان وCORS |
| `BusinessCalendarProviderTests.cs` | اختبارات BusinessCalendarProvider |
| `CatalogConstraintTests.cs` | اختبارات CatalogConstraint |
| `CatalogTestBase.cs` | أساس اختبارات Catalog |
| `CategoryTests.cs` | اختبارات Category |
| `ClientVersionTests.cs` | اختبارات فحص إصدار العميل |
| `DatabaseResetTests.cs` | اختبارات تفريغ قاعدة الاختبار بين الاختبارات |
| `DatabaseSeederTests.cs` | اختبارات الـ Seeder |
| `DateHandlingTests.cs` | اختبارات معالجة التواريخ |
| `DocumentNumberServiceTests.cs` | اختبارات ترقيم المستندات (منها 50 معاملة متوازية) |
| `Elmahata.IntegrationTests.csproj` | مشروع Elmahata.IntegrationTests |
| `ErrorHandlingTests.cs` | اختبارات شكل الأخطاء وتعارض الحفظ |
| `Group2GateTests.cs` | اختبارات Group2Gate |
| `Group3GateTests.cs` | بوابات جودة المجموعة 3: الصلاحيات و[Idempotent] وصلاحيات الصاحب |
| `HealthTests.cs` | اختبارات /health |
| `HttpCurrentUserTests.cs` | اختبارات المستخدم الحالي من الطلب |
| `IdempotencyTests.cs` | اختبارات منع تكرار العمليات |
| `ImportApplyEndpointsTests.cs` | اختبارات ImportApplyEndpoints |
| `ImportPreviewEndpointsTests.cs` | اختبارات ImportPreviewEndpoints |
| `ImportTemplateEndpointTests.cs` | اختبارات ImportTemplateEndpoint |
| `ImportTestBase.cs` | أساس اختبارات Import |
| `KebabCaseRouteTests.cs` | اختبارات أسماء المسارات |
| `LoggingTests.cs` | اختبارات السجلات بدون أسرار |
| `LogSettingsTests.cs` | اختبارات إعدادات السجلات |
| `OwnerPasswordTests.cs` | اختبارات كلمة مرور الصاحب |
| `PaymentMethodTests.cs` | اختبارات PaymentMethod |
| `PermissionServiceTests.cs` | اختبارات حساب الصلاحيات |
| `PlatformQualityTests.cs` | اختبارات بوابات الجودة: كل endpoint محمي وأكواد الصلاحيات في الكتالوج |
| `PrintProfileLogoTests.cs` | اختبارات شعار قالب الطباعة |
| `PrintProfileTestBase.cs` | أساس اختبارات الطباعة والفروع (عملاء Staff وOwner) |
| `PrintProfileTests.cs` | اختبارات قوالب الطباعة |
| `ProductCodeTests.cs` | اختبارات ProductCode |
| `ProductImportApplyTests.cs` | اختبارات ProductImportApply |
| `ProductImportPreviewTests.cs` | اختبارات ProductImportPreview |
| `ProductSheetReaderTests.cs` | اختبارات ProductSheetReader |
| `ProductTests.cs` | اختبارات Product |
| `ProductUnitServiceTests.cs` | اختبارات ProductUnitService |
| `PurchaseInvoiceTests.cs` | اختبارات فواتير الشراء والإلغاء والدفع الفوري |
| `PurchaseReturnTests.cs` | اختبارات مرتجعات الشراء والوحدات المسلسلة والاسترداد |
| `RateLimitTests.cs` | اختبارات حدود الطلبات |
| `RoleManagementTests.cs` | اختبارات إدارة الأدوار |
| `SaveConflictDetectorTests.cs` | اختبارات كشف تعارض الحفظ |
| `SerialLockTests.cs` | اختبارات SerialLock |
| `SerialStockGuardTests.cs` | اختبارات SerialStockGuard |
| `SerialUnitsConcurrencyTests.cs` | اختبارات SerialUnitsConcurrency |
| `SerialUnitsEndpointsTests.cs` | اختبارات SerialUnitsEndpoints |
| `SettingsTests.cs` | اختبارات الإعدادات |
| `ShiftHolderTests.cs` | اختبارات إغلاق ومنع تعطيل صاحب الوردية |
| `ShiftTestBase.cs` | أساس اختبارات الورديات |
| `ShiftTests.cs` | اختبارات الورديات |
| `SoftDeletePersistenceTests.cs` | اختبارات SoftDeletePersistence |
| `StartupTests.cs` | اختبارات إقلاع التطبيق وفحص الإعدادات |
| `StockConcurrencyTests.cs` | اختبارات StockConcurrency |
| `StockCountConcurrencyTests.cs` | اختبارات StockCountConcurrency |
| `StockCountEndpointsTests.cs` | اختبارات StockCountEndpoints |
| `StockCountEntryTests.cs` | اختبارات StockCountEntry |
| `StockCountFreezeTests.cs` | اختبارات StockCountFreeze |
| `StockCountGuardPersistenceTests.cs` | اختبارات StockCountGuardPersistence |
| `StockCountPostingConcurrencyTests.cs` | اختبارات StockCountPostingConcurrency |
| `StockCountPostingEndpointsTests.cs` | اختبارات StockCountPostingEndpoints |
| `StockCountPostingTests.cs` | اختبارات StockCountPosting |
| `StockCountServiceTests.cs` | اختبارات StockCountService |
| `StockCountTestBase.cs` | أساس اختبارات StockCount |
| `StockEndpointsTests.cs` | اختبارات StockEndpoints |
| `StockRowLockTests.cs` | اختبارات StockRowLock |
| `StockServiceTests.cs` | اختبارات StockService |
| `SupplierPaymentAndAccountTests.cs` | اختبارات دفعات الموردين وكشف الحساب والتسويات |
| `SupplierReportTests.cs` | اختبارات تقارير أرصدة الموردين والمشتريات |
| `SupplierTests.cs` | اختبارات Supplier |
| `TerminalPrinterTests.cs` | اختبارات طابعات الأجهزة وإعداد الطباعة |
| `TerminalTests.cs` | اختبارات الأجهزة |
| `TestDatabaseGuardTests.cs` | اختبارات حارس اسم قاعدة الاختبار (\_Test) |
| `UserManagementTests.cs` | اختبارات إدارة الموظفين |
| `VariantAttributeTests.cs` | اختبارات VariantAttribute |
| `VariantLabelDataTests.cs` | اختبارات VariantLabelData |

### `backend/tests/Elmahata.IntegrationTests/Support/`

| الملف | الوصف |
| --- | --- |
| `AccessProbeController.cs` | Controller اختبار للصلاحيات |
| `AccessTest.cs` | أساس اختبارات الوصول |
| `ApiFactory.cs` | تشغيل التطبيق للاختبار |
| `DatabaseTest.cs` | أساس اختبارات القاعدة |
| `DatabaseTestGroup.cs` | مجموعة اختبارات تشارك القاعدة |
| `DateProbeController.cs` | Controller اختبار للتواريخ |
| `ErrorProbeController.cs` | Controller اختبار للأخطاء |
| `IdempotencyProbeController.cs` | Controller اختبار لمنع التكرار |
| `NetworkTest.cs` | أساس اختبارات الشبكة |
| `RemoteAddressFilter.cs` | تحديد عنوان IP في الاختبار |
| `RequestAwareCurrentUser.cs` | مستخدم الاختبار حسب الطلب |
| `TestClock.cs` | ساعة الاختبار |
| `TestCurrentUser.cs` | مستخدم اختبار ثابت |
| `TestDatabaseGuard.cs` | يرفض قاعدة لا ينتهي اسمها بـ \_Test |

### `backend/tests/Elmahata.UnitTests/`

| الملف | الوصف |
| --- | --- |
| `Elmahata.UnitTests.csproj` | مشروع Elmahata.UnitTests |

### `backend/tests/Elmahata.UnitTests/Authorization/`

| الملف | الوصف |
| --- | --- |
| `PermissionCatalogTests.cs` | اختبارات كتالوج الصلاحيات |

### `backend/tests/Elmahata.UnitTests/Common/`

| الملف | الوصف |
| --- | --- |
| `CashAmountAttributeTests.cs` | اختبارات تحقق المبلغ النقدي |
| `MillimetersAttributeTests.cs` | اختبارات تحقق المقاس |

### `backend/tests/Elmahata.UnitTests/Domain/`

| الملف | الوصف |
| --- | --- |
| `AttributesKeyTests.cs` | اختبارات AttributesKey |
| `EgyptianNationalIdTests.cs` | اختبارات EgyptianNationalId |
| `LoginLockoutTests.cs` | اختبارات قفل الحساب |
| `MoneyTests.cs` | اختبارات Money |
| `PasswordPolicyTests.cs` | اختبارات سياسة كلمة المرور |
| `PurchasingRulesTests.cs` | اختبارات PurchasingRules |
| `RefreshTokenTests.cs` | اختبارات الـ Refresh token |
| `SearchNormalizerTests.cs` | اختبارات SearchNormalizer |
| `SerialNumberTests.cs` | اختبارات SerialNumber |
| `ShiftTests.cs` | اختبارات كيان الوردية |
| `UserTests.cs` | اختبارات كيان المستخدم |
| `WeightedAverageCostTests.cs` | اختبارات WeightedAverageCost |

### `backend/tests/Elmahata.UnitTests/Fakes/`

| الملف | الوصف |
| --- | --- |
| `FakeClock.cs` | ساعة وهمية |
| `FakeCurrentUser.cs` | مستخدم حالي وهمي |
| `SuppressSaveInterceptor.cs` | تعطيل الحفظ لاختبار التتبع |

### `backend/tests/Elmahata.UnitTests/Identity/`

| الملف | الوصف |
| --- | --- |
| `AccountUnlockTests.cs` | اختبارات فك قفل الحساب |

### `backend/tests/Elmahata.UnitTests/Numbering/`

| الملف | الوصف |
| --- | --- |
| `DefaultDocumentSequencesTests.cs` | اختبارات تسلسلات الترقيم الافتراضية |
| `DocumentNumberFormatTests.cs` | اختبارات صيغة الرقم |

### `backend/tests/Elmahata.UnitTests/Persistence/`

| الملف | الوصف |
| --- | --- |
| `AppDbContextModelTests.cs` | اختبارات نموذج القاعدة والفلاتر |
| `AppendOnlyTests.cs` | اختبارات AppendOnly |
| `AuditInterceptorTests.cs` | اختبارات AuditInterceptor |
| `CatalogModelTests.cs` | اختبارات CatalogModel |
| `ConnectionStringPolicyTests.cs` | اختبارات حارس MARS |
| `GuardInterceptorTests.cs` | اختبارات حراس الحفظ (السجل والوردية المغلقة) |
| `SoftDeleteTests.cs` | اختبارات SoftDelete |
| `StockCountGuardTests.cs` | اختبارات StockCountGuard |
| `TestDbContext.cs` | سياق وحدات للاختبار |

### `backend/tests/Elmahata.UnitTests/Printing/`

| الملف | الوصف |
| --- | --- |
| `PrintLogoFileTests.cs` | اختبارات فحص الشعار |

### `backend/tests/Elmahata.UnitTests/Security/`

| الملف | الوصف |
| --- | --- |
| `JwtSettingsValidatorTests.cs` | اختبارات فحص إعدادات Jwt |
| `JwtTokenServiceTests.cs` | اختبارات توكن الدخول |
| `Pbkdf2PasswordHasherTests.cs` | اختبارات تشفير كلمات المرور |
| `PiiEncryptionTests.cs` | اختبارات PiiEncryption |
| `RefreshTokenGeneratorTests.cs` | اختبارات توليد الـ Refresh token |
| `TemporaryPasswordGeneratorTests.cs` | اختبارات كلمة المرور المؤقتة |

### `backend/tests/Elmahata.UnitTests/Stock/`

| الملف | الوصف |
| --- | --- |
| `StockLockOrderTests.cs` | اختبارات StockLockOrder |

### `backend/tests/Elmahata.UnitTests/Time/`

| الملف | الوصف |
| --- | --- |
| `BusinessCalendarTests.cs` | اختبارات يوم العمل والأسبوع |
| `SystemClockTests.cs` | اختبارات الساعة |

### `docs/`

| الملف | الوصف |
| --- | --- |
| `PROJECT-STATE.md` | حالة المشروع: المراحل والقرارات والبنود المفتوحة |
| `PROJECT-STRUCTURE.md` | هيكل المشروع (هذا الملف) |
| `v4.pdf` | وثيقة المتطلبات v4 |

### `docs/adr/`

| الملف | الوصف |
| --- | --- |
| `0001-classic-sln.md` | قرار: ملف sln الكلاسيكي |
| `0002-application-depends-on-ef-core.md` | قرار: Application يعتمد على EF Core |
| `0003-test-database.md` | قرار: قاعدة الاختبارات (\_Test) |
| `0004-manual-api-versioning.md` | قرار: إصدار الـ API يدوياً |
| `0005-stay-on-dotnet-8.md` | قرار: البقاء على .NET 8 |
| `0006-stock-concurrency-row-lock.md` | قرار: قفل الصفوف لتزامن المخزون |
| `0007-lock-order-and-numbering.md` | قرار: ترتيب الأقفال والترقيم (المخزون ← رصيد المورد ← الترقيم) |

### `docs/deploy/`

| الملف | الوصف |
| --- | --- |
| `backup.ps1` | نسخ احتياطي ورفع على Google Drive |
| `build-bundle.ps1` | بناء efbundle.exe |
| `ENV.md` | متغيرات البيئة في الإنتاج |
| `restore-test.ps1` | اختبار استرجاع النسخة |
| `RUNBOOK.md` | دليل النشر والتشغيل |

### `docs/deploy/sql/`

| الملف | الوصف |
| --- | --- |
| `01-app-login.sql` | حساب التشغيل بصلاحيات أدنى وDENY على ActivityLogs وStockMovements وSupplierEntries وCustomerEntries |

### `docs/erd/`

| الملف | الوصف |
| --- | --- |
| `ERD-01-Foundation.md` | ERD المجموعة 1 (الإصدار 5) |
| `ERD-02-Products-Inventory.md` | ERD المجموعة 2: المنتجات والمخزون |
| `ERD-03-Suppliers-Purchasing.md` | ERD المجموعة 3: الموردون والمشتريات |

### `docs/plans/`

| الملف | الوصف |
| --- | --- |
| `PLAN-01-Foundation.md` | خطة المجموعة 1 |

### ملفات المجموعة 4

| المسار | المسؤولية |
| --- | --- |
| `backend/src/Elmahata.Domain/Customers/` و`Sales/` | العميل والدفتر والفواتير والمرتجعات والاستبدال وحساباتها. |
| `backend/src/Elmahata.Application/Customers/` و`Sales/` | ملف العميل وكشف الحساب والسندات، تجهيز البيع وترحيله وتصحيحه واستعلاماته. |
| `backend/src/Elmahata.API/Controllers/` | `CustomersController` و`CustomerPaymentsController` و`SaleInvoicesController` و`SaleReturnsController` و`ExchangesController` و`SaleMovementController`. |
| `backend/src/Elmahata.Infrastructure/Persistence/` | ترحيلات العملاء والمبيعات، إعدادات الجداول، الأقفال وعزل الفرع. |
| `backend/src/Elmahata.Infrastructure/Exports/` | إنتاج Excel وPDF وخطوط التقرير. |
| `backend/tests/Elmahata.IntegrationTests/` | `Group4GateTests`، واختبارات الترحيل والترحيل المالي والتصحيح وعزل الفروع. |
| `docs/erd/ERD-04-Customers-Sales.md` و`docs/plans/PLAN-04-Customers-Sales.md` | النموذج المنفّذ وعقود الواجهة وأدلة الإقفال. |
| `docs/deploy/sql/00-group4-legacy-review.sql` | فحص معرّفات حسابات الموقع وإحالات سطور البيع القديمة قبل الترحيل. |

## 4. أين أضع ملفاً جديداً؟

| ما تضيفه | مكانه |
| --- | --- |
| كيان أو Enum جديد | `backend/src/Elmahata.Domain/<الوحدة>/` |
| خدمة أو طلبات وردود لوحدة جديدة | `backend/src/Elmahata.Application/<الوحدة>/` (Errors وRequests وDetails وReader وService) |
| إعداد جدول جديد أو Migration | `backend/src/Elmahata.Infrastructure/Persistence/Configurations/` ثم `dotnet ef migrations add` من `backend\` |
| Controller جديد | `backend/src/Elmahata.API/Controllers/` يرث `ApiControllerBase`، مع `<الوحدة>Registration.cs` في مجلد الوحدة بـ API |
| صلاحية جديدة | `PermissionCatalog.cs` فقط (المصدر الوحيد)، ثم `[HasPermission]` على الـ endpoint |
| اختبار وحدات | `backend/tests/Elmahata.UnitTests/<الموضوع>/` |
| اختبار تكامل | `backend/tests/Elmahata.IntegrationTests/` وفوقه `Support/` للأساسات |
| قرار معماري | `docs/adr/000N-<الاسم>.md` |
| إعداد بيئة جديد | `docs/deploy/ENV.md` |

## المجموعة 5 — المالية والمرتبات

| المسار | المسؤولية |
| --- | --- |
| `backend/src/Elmahata.Domain/Finance/` | كيانات دفتر الأموال والمصروفات والمرتبات وحساباتها. |
| `backend/src/Elmahata.Application/Finance/` | تفعيل الفرع وحركة الحسابات والربط بسندات البيع والشراء، واعتماد المرتبات وصرفها والتقارير. |
| `backend/src/Elmahata.Infrastructure/Persistence/FinanceRowLocks.cs` | أقفال حسابات الأموال والموظفين ضمن المعاملة. |
| `backend/src/Elmahata.Infrastructure/Persistence/Configurations/FinanceConfigurations.cs` | إعدادات الجداول والقيود والفهارس. |
| `backend/src/Elmahata.Infrastructure/Exports/FinanceReportFiles.cs` | إخراج Excel وPDF من بيانات التقرير المصرّح بها. |
| `backend/src/Elmahata.API/Controllers/` | `CashboxController` و`WalletsController` و`ExpenseCategoriesController` و`ExpensesController` و`EmployeesController` و`PayrollController` و`FinanceReportsController`. |
| `backend/tests/Elmahata.IntegrationTests/` | التفعيل والترحيل والحماية في `Finance*Tests`، والمرتبات في `PayrollApprovalTests`، وفحوصات التسليم في `Group5*Tests`. |
| `docs/deploy/sql/` | معاينة ما قبل التفعيل، ومنح التشغيل، ومطابقة ما بعد الترحيل. |
