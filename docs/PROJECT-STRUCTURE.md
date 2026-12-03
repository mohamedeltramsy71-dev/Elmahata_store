# هيكل المشروع: المجموعة 1 (الأساس)

> مأخوذ من `git ls-files` بتاريخ 2026-12-03 (381 ملفاً متتبَّعاً، بدون `bin` و`obj`). لا تحتوي على أي أسرار.

## 1. نظرة عامة

| المجلد | الغرض | عدد الملفات |
|---|---|---|
| `backend/src/Elmahata.Domain/` | الكيانات والقواعد البسيطة، بلا اعتماد على أي طبقة | 33 |
| `backend/src/Elmahata.Application/` | منطق العمل والخدمات والواجهات (يعتمد على Domain وEF Core فقط) | 121 |
| `backend/src/Elmahata.Infrastructure/` | قاعدة البيانات والـ Migrations والأمان والترقيم (يعتمد على Application) | 38 |
| `backend/src/Elmahata.API/` | الـ Controllers وإعدادات الـ Middleware والأمان (نقطة التشغيل) | 71 |
| `backend/tests/Elmahata.UnitTests/` | اختبارات الوحدات (182) | 29 |
| `backend/tests/Elmahata.ArchitectureTests/` | الاختبارات المعمارية (12) | 8 |
| `backend/tests/Elmahata.IntegrationTests/` | اختبارات التكامل على SQL Server (461) | 56 |
| `docs/` | الوثائق وملفات النشر | 15 |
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
│   │   │   ├── Common/
│   │   │   │   ├── ErrorResponses.cs
│   │   │   │   └── KebabCaseParameterTransformer.cs
│   │   │   ├── Controllers/
│   │   │   │   ├── ActivityLogsController.cs
│   │   │   │   ├── ApiControllerBase.cs
│   │   │   │   ├── AppController.cs
│   │   │   │   ├── AuthController.cs
│   │   │   │   ├── BranchesController.cs
│   │   │   │   ├── PermissionsController.cs
│   │   │   │   ├── PrintProfilesController.cs
│   │   │   │   ├── RolesController.cs
│   │   │   │   ├── SettingsController.cs
│   │   │   │   ├── ShiftsController.cs
│   │   │   │   ├── TerminalsController.cs
│   │   │   │   └── UsersController.cs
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
│   │   │   ├── Printing/
│   │   │   │   └── PrintProfileRegistration.cs
│   │   │   ├── Properties/
│   │   │   │   └── launchSettings.json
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
│   │   │   │   ├── IClock.cs
│   │   │   │   ├── ICurrentUser.cs
│   │   │   │   ├── IDatabasePing.cs
│   │   │   │   ├── IPasswordHasher.cs
│   │   │   │   ├── IRefreshTokenGenerator.cs
│   │   │   │   ├── IRequestOrigin.cs
│   │   │   │   ├── ISaveConflictDetector.cs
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
│   │   │   ├── Idempotency/
│   │   │   │   ├── IdempotencyDecision.cs
│   │   │   │   ├── IdempotencyOutcome.cs
│   │   │   │   ├── IdempotencyService.cs
│   │   │   │   ├── IdempotentRequest.cs
│   │   │   │   └── StoredResponse.cs
│   │   │   ├── Numbering/
│   │   │   │   ├── DefaultDocumentSequences.cs
│   │   │   │   ├── DocumentNumber.cs
│   │   │   │   ├── DocumentNumberFormat.cs
│   │   │   │   └── IDocumentNumberService.cs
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
│   │   │   ├── Roles/
│   │   │   │   ├── RoleErrors.cs
│   │   │   │   ├── RoleReader.cs
│   │   │   │   ├── RoleRequests.cs
│   │   │   │   ├── RoleResponses.cs
│   │   │   │   ├── RoleService.cs
│   │   │   │   └── RoleSnapshot.cs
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
│   │   │   │   ├── OpeningShiftCashCalculator.cs
│   │   │   │   ├── ShiftCloseAttempt.cs
│   │   │   │   ├── ShiftCount.cs
│   │   │   │   ├── ShiftDetails.cs
│   │   │   │   ├── ShiftErrors.cs
│   │   │   │   ├── ShiftListItem.cs
│   │   │   │   ├── ShiftListQuery.cs
│   │   │   │   ├── ShiftReader.cs
│   │   │   │   ├── ShiftRequests.cs
│   │   │   │   └── ShiftService.cs
│   │   │   ├── Terminals/
│   │   │   │   ├── TerminalDetails.cs
│   │   │   │   ├── TerminalErrors.cs
│   │   │   │   ├── TerminalReader.cs
│   │   │   │   ├── TerminalRequests.cs
│   │   │   │   ├── TerminalService.cs
│   │   │   │   └── TerminalSnapshot.cs
│   │   │   ├── Time/
│   │   │   │   └── BusinessCalendar.cs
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
│   │   │   ├── Common/
│   │   │   │   ├── AuditableEntity.cs
│   │   │   │   ├── IBranchOwned.cs
│   │   │   │   ├── ISoftDelete.cs
│   │   │   │   └── Money.cs
│   │   │   ├── Customers/
│   │   │   │   ├── CustomerAccount.cs
│   │   │   │   └── CustomerPasswordReset.cs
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
│   │   │   ├── Numbering/
│   │   │   │   ├── DocumentSequence.cs
│   │   │   │   └── DocumentType.cs
│   │   │   ├── Printing/
│   │   │   │   ├── BarcodeLabelSettings.cs
│   │   │   │   ├── PrintingEnums.cs
│   │   │   │   ├── PrintProfile.cs
│   │   │   │   ├── ReceiptSettings.cs
│   │   │   │   └── TerminalPrinter.cs
│   │   │   ├── Settings/
│   │   │   │   └── AppSetting.cs
│   │   │   ├── Shifts/
│   │   │   │   ├── Shift.cs
│   │   │   │   └── ShiftStatus.cs
│   │   │   ├── Terminals/
│   │   │   │   └── Terminal.cs
│   │   │   └── Elmahata.Domain.csproj
│   │   └── Elmahata.Infrastructure/
│   │       ├── Numbering/
│   │       │   └── DocumentNumberService.cs
│   │       ├── Persistence/
│   │       │   ├── Configurations/
│   │       │   │   ├── AuditConfigurations.cs
│   │       │   │   ├── CustomerConfigurations.cs
│   │       │   │   ├── IdentityConfigurations.cs
│   │       │   │   ├── OperationsConfigurations.cs
│   │       │   │   ├── OrganizationConfigurations.cs
│   │       │   │   ├── PrintingConfigurations.cs
│   │       │   │   └── SignInColumns.cs
│   │       │   ├── Interceptors/
│   │       │   │   ├── AppendOnlyGuard.cs
│   │       │   │   ├── AuditInterceptor.cs
│   │       │   │   ├── ChangeInspectionInterceptor.cs
│   │       │   │   └── ClosedShiftGuard.cs
│   │       │   ├── Migrations/
│   │       │   │   ├── 20261128203941_InitialFoundation.cs
│   │       │   │   ├── 20261128203941_InitialFoundation.Designer.cs
│   │       │   │   ├── 20261130044424_ActivityLogForeignKeys.cs
│   │       │   │   ├── 20261130044424_ActivityLogForeignKeys.Designer.cs
│   │       │   │   ├── 20261201183716_AddShiftListIndexes.cs
│   │       │   │   ├── 20261201183716_AddShiftListIndexes.Designer.cs
│   │       │   │   ├── 20261202132400_AddPrintProfileNameIndex.cs
│   │       │   │   ├── 20261202132400_AddPrintProfileNameIndex.Designer.cs
│   │       │   │   └── AppDbContextModelSnapshot.cs
│   │       │   ├── Seeding/
│   │       │   │   └── DatabaseSeeder.cs
│   │       │   ├── AppDbContext.cs
│   │       │   ├── ConnectionStringPolicy.cs
│   │       │   ├── DatabasePing.cs
│   │       │   ├── DesignTimeDbContextFactory.cs
│   │       │   ├── SaveConflictDetector.cs
│   │       │   └── UserRowLock.cs
│   │       ├── Security/
│   │       │   ├── JwtSettings.cs
│   │       │   ├── JwtSettingsValidator.cs
│   │       │   ├── JwtTokenService.cs
│   │       │   ├── Pbkdf2PasswordHasher.cs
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
│   │   │   ├── BrowserSecurityTests.cs
│   │   │   ├── ClientVersionTests.cs
│   │   │   ├── DatabaseResetTests.cs
│   │   │   ├── DatabaseSeederTests.cs
│   │   │   ├── DateHandlingTests.cs
│   │   │   ├── DocumentNumberServiceTests.cs
│   │   │   ├── Elmahata.IntegrationTests.csproj
│   │   │   ├── ErrorHandlingTests.cs
│   │   │   ├── HealthTests.cs
│   │   │   ├── HttpCurrentUserTests.cs
│   │   │   ├── IdempotencyTests.cs
│   │   │   ├── KebabCaseRouteTests.cs
│   │   │   ├── LoggingTests.cs
│   │   │   ├── LogSettingsTests.cs
│   │   │   ├── OwnerPasswordTests.cs
│   │   │   ├── PermissionServiceTests.cs
│   │   │   ├── PlatformQualityTests.cs
│   │   │   ├── PrintProfileLogoTests.cs
│   │   │   ├── PrintProfileTestBase.cs
│   │   │   ├── PrintProfileTests.cs
│   │   │   ├── RateLimitTests.cs
│   │   │   ├── RoleManagementTests.cs
│   │   │   ├── SaveConflictDetectorTests.cs
│   │   │   ├── SettingsTests.cs
│   │   │   ├── ShiftHolderTests.cs
│   │   │   ├── ShiftTestBase.cs
│   │   │   ├── ShiftTests.cs
│   │   │   ├── StartupTests.cs
│   │   │   ├── TerminalPrinterTests.cs
│   │   │   ├── TerminalTests.cs
│   │   │   ├── TestDatabaseGuardTests.cs
│   │   │   └── UserManagementTests.cs
│   │   └── Elmahata.UnitTests/
│   │       ├── Authorization/
│   │       │   └── PermissionCatalogTests.cs
│   │       ├── Common/
│   │       │   ├── CashAmountAttributeTests.cs
│   │       │   └── MillimetersAttributeTests.cs
│   │       ├── Domain/
│   │       │   ├── LoginLockoutTests.cs
│   │       │   ├── MoneyTests.cs
│   │       │   ├── PasswordPolicyTests.cs
│   │       │   ├── RefreshTokenTests.cs
│   │       │   ├── ShiftTests.cs
│   │       │   └── UserTests.cs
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
│   │       │   ├── AuditInterceptorTests.cs
│   │       │   ├── ConnectionStringPolicyTests.cs
│   │       │   ├── GuardInterceptorTests.cs
│   │       │   └── TestDbContext.cs
│   │       ├── Printing/
│   │       │   └── PrintLogoFileTests.cs
│   │       ├── Security/
│   │       │   ├── JwtSettingsValidatorTests.cs
│   │       │   ├── JwtTokenServiceTests.cs
│   │       │   ├── Pbkdf2PasswordHasherTests.cs
│   │       │   ├── RefreshTokenGeneratorTests.cs
│   │       │   └── TemporaryPasswordGeneratorTests.cs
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
│   │   └── 0005-stay-on-dotnet-8.md
│   ├── deploy/
│   │   ├── sql/
│   │   │   └── 01-app-login.sql
│   │   ├── backup.ps1
│   │   ├── build-bundle.ps1
│   │   ├── ENV.md
│   │   ├── restore-test.ps1
│   │   └── RUNBOOK.md
│   ├── erd/
│   │   └── ERD-01-Foundation.md
│   ├── plans/
│   │   └── PLAN-01-Foundation.md
│   ├── PROJECT-STATE.md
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
|---|---|
| `.editorconfig` | قواعد التنسيق والتحليل (الـ Warnings أخطاء) |
| `.gitattributes` | قواعد نهايات الأسطر في Git |
| `.gitignore` | استبعاد الملفات (أسرار، bin وobj، مخرجات البناء) |
| `README.md` | تعريف المشروع وطريقة البدء |
| `global.json` | تثبيت نسخة الـ SDK (8.0.421) |

### `.config/`
| الملف | الوصف |
|---|---|
| `dotnet-tools.json` | أدوات dotnet المحلية (dotnet-ef 8.0.34) |

### `.github/workflows/`
| الملف | الوصف |
|---|---|
| `ci.yml` | خط CI: بناء واختبارات على حاوية SQL Server وفحص الأسرار |

### `backend/`
| الملف | الوصف |
|---|---|
| `Directory.Build.props` | إعدادات مشتركة لكل المشاريع (TreatWarningsAsErrors وغيرها) |
| `Directory.Packages.props` | إدارة إصدارات الباكدجات مركزياً (CPM) |
| `Elmahata.sln` | ملف الحل |

### `backend/src/Elmahata.API/`
| الملف | الوصف |
|---|---|
| `Elmahata.API.csproj` | مشروع Elmahata.API |
| `Program.cs` | نقطة بداية التطبيق وترتيب الـ Middleware |
| `appsettings.Development.json` | إعدادات التطوير (بدون أسرار) |
| `appsettings.json` | الإعدادات الافتراضية (بدون أسرار) |

### `backend/src/Elmahata.API/Activity/`
| الملف | الوصف |
|---|---|
| `ActivityRegistration.cs` | تسجيل خدمات سجل النشاط في DI |
| `HttpRequestOrigin.cs` | قراءة عنوان IP للطلب لسجل النشاط |

### `backend/src/Elmahata.API/Branches/`
| الملف | الوصف |
|---|---|
| `BranchRegistration.cs` | تسجيل خدمات الفروع |

### `backend/src/Elmahata.API/Common/`
| الملف | الوصف |
|---|---|
| `ErrorResponses.cs` | تحويل Error إلى رد HTTP (ToResponse) |
| `KebabCaseParameterTransformer.cs` | تحويل أسماء المسارات إلى kebab-case |

### `backend/src/Elmahata.API/Controllers/`
| الملف | الوصف |
|---|---|
| `ActivityLogsController.cs` | سجل النشاط (للصاحب) |
| `ApiControllerBase.cs` | الأساس لكل الـ Controllers: المسار api/v1/[controller] |
| `AppController.cs` | معلومات الخادم والإصدار (GET app/info) |
| `AuthController.cs` | الدخول والتجديد والخروج وتغيير كلمة المرور وme |
| `BranchesController.cs` | إدارة الفروع |
| `PermissionsController.cs` | عرض كتالوج الصلاحيات |
| `PrintProfilesController.cs` | قوالب الطباعة والشعار |
| `RolesController.cs` | إدارة الأدوار |
| `SettingsController.cs` | إعدادات المحل العامة وتجاوزات الفروع |
| `ShiftsController.cs` | فتح وإغلاق الورديات وعرضها |
| `TerminalsController.cs` | أجهزة الكاشير وطابعاتها وإعداد الطباعة |
| `UsersController.cs` | إدارة الموظفين وصلاحياتهم |

### `backend/src/Elmahata.API/Dates/`
| الملف | الوصف |
|---|---|
| `UtcDateRegistration.cs` | تسجيل معالجة التواريخ بـ UTC |
| `UtcDateTimeJsonConverter.cs` | قراءة وكتابة التواريخ في JSON بـ UTC |
| `UtcDateTimeModelBinder.cs` | قراءة التواريخ من Query بـ UTC |
| `UtcDateTimeModelBinderProvider.cs` | مزود الـ ModelBinder للتواريخ |
| `UtcDateTimeText.cs` | تحليل نص التاريخ ورفض الوقت بدون Z أو offset |

### `backend/src/Elmahata.API/Documentation/`
| الملف | الوصف |
|---|---|
| `ApiDocumentationRegistration.cs` | Swagger (في التطوير فقط) |

### `backend/src/Elmahata.API/Errors/`
| الملف | الوصف |
|---|---|
| `ApiProblem.cs` | شكل ProblemDetails الموحد للأخطاء |
| `CorrelationIdMiddleware.cs` | X-Correlation-Id لكل طلب |
| `ErrorHandlingRegistration.cs` | تسجيل معالجة الأخطاء |
| `GlobalExceptionHandler.cs` | معالج الاستثناءات بدون تفاصيل داخلية |
| `ProblemResult.cs` | نتيجة ProblemDetails |
| `StatusCodeProblems.cs` | ردود 401 و403 و404 بنفس الشكل الموحد |
| `ValidationResponses.cs` | ردود أخطاء التحقق برسائل عربية |

### `backend/src/Elmahata.API/Health/`
| الملف | الوصف |
|---|---|
| `DatabaseHealthCheck.cs` | فحص اتصال القاعدة |
| `HealthRegistration.cs` | تسجيل /health |
| `HealthResponse.cs` | رد /health (status وdatabase فقط) |

### `backend/src/Elmahata.API/Idempotency/`
| الملف | الوصف |
|---|---|
| `IdempotencyCleanupService.cs` | مهمة يومية لحذف المفاتيح المنتهية |
| `IdempotencyFilter.cs` | فلتر [Idempotent] لمنع تكرار العمليات |
| `IdempotencyRegistration.cs` | تسجيل خدمات منع التكرار |
| `IdempotentAttribute.cs` | Attribute [Idempotent] |

### `backend/src/Elmahata.API/Logging/`
| الملف | الوصف |
|---|---|
| `LogSettings.cs` | إعدادات السجلات (Logs:*) |
| `LoggingRegistration.cs` | ضبط Serilog (ملفات JSON يومية) |
| `RequestLoggingMiddleware.cs` | سطر واحد لكل طلب بدون أسرار |

### `backend/src/Elmahata.API/Printing/`
| الملف | الوصف |
|---|---|
| `PrintProfileRegistration.cs` | تسجيل خدمات قوالب الطباعة وطابعات الأجهزة |

### `backend/src/Elmahata.API/Properties/`
| الملف | الوصف |
|---|---|
| `launchSettings.json` | عناوين التشغيل المحلي (5000 و5001) |

### `backend/src/Elmahata.API/Security/`
| الملف | الوصف |
|---|---|
| `AllowBeforePasswordChangeAttribute.cs` | يسمح بالـ endpoint أثناء كلمة المرور المؤقتة |
| `ClaimsPrincipalExtensions.cs` | قراءة المعرّفات من توكن الدخول |
| `CorsSettings.cs` | إعدادات CORS (Cors:*) |
| `HasPermissionAttribute.cs` | Attribute [HasPermission("...")] |
| `HttpCurrentUser.cs` | المستخدم الحالي من الطلب |
| `JwtBearerOptionsSetup.cs` | إعداد التحقق من توكن JWT |
| `NetworkProtectionRegistration.cs` | CORS وRate limiting وForwardedHeaders وHSTS |
| `PasswordChangeGate.cs` | تقييد المستخدم بكلمة مرور مؤقتة |
| `PermissionAuthorization.cs` | معالج التحقق من الصلاحية |
| `PermissionPolicyProvider.cs` | سياسة لكل صلاحية ديناميكياً |
| `RateLimitPolicies.cs` | سياسات حدود الطلبات (دخول وتجديد وعام) |
| `RateLimitSettings.cs` | إعدادات حدود الطلبات (RateLimits:*) |
| `RefreshCookie.cs` | Cookie التجديد للموقع (HttpOnly) |
| `SecurityHeadersMiddleware.cs` | ترويسات الأمان |
| `SecurityRegistration.cs` | تسجيل المصادقة والصلاحيات |

### `backend/src/Elmahata.API/Settings/`
| الملف | الوصف |
|---|---|
| `SettingsRegistration.cs` | تسجيل خدمات الإعدادات |

### `backend/src/Elmahata.API/Shifts/`
| الملف | الوصف |
|---|---|
| `ShiftRegistration.cs` | تسجيل خدمات الأجهزة والورديات |

### `backend/src/Elmahata.API/Users/`
| الملف | الوصف |
|---|---|
| `UserManagementRegistration.cs` | تسجيل خدمات الموظفين والأدوار |

### `backend/src/Elmahata.API/Versioning/`
| الملف | الوصف |
|---|---|
| `AllowAnyClientVersionAttribute.cs` | يعفي endpoint من فحص نسخة العميل |
| `AppInfoResponse.cs` | رد app/info |
| `ClientVersion.cs` | تحليل ومقارنة إصدار العميل |
| `ClientVersionGate.cs` | رفض العميل الأقدم (426) أو بدون إصدار (400) |
| `ClientVersionSettings.cs` | إعدادات Api:MinClientVersion |
| `ServerVersion.cs` | إصدار الخادم |
| `VersioningRegistration.cs` | تسجيل فحص الإصدار |

### `backend/src/Elmahata.Application/`
| الملف | الوصف |
|---|---|
| `Elmahata.Application.csproj` | مشروع Elmahata.Application |

### `backend/src/Elmahata.Application/Abstractions/`
| الملف | الوصف |
|---|---|
| `AccessToken.cs` | توكن الدخول ومدة صلاحيته |
| `IActivityLogger.cs` | واجهة تسجيل النشاط |
| `IAppDbContext.cs` | واجهة قاعدة البيانات للتطبيق |
| `IBusinessCalendar.cs` | يوم العمل بتوقيت القاهرة |
| `IClock.cs` | الوقت (المصدر الوحيد للوقت) |
| `ICurrentUser.cs` | المستخدم الحالي والفرع وصلاحية كل الفروع |
| `IDatabasePing.cs` | فحص اتصال القاعدة |
| `IPasswordHasher.cs` | تشفير كلمات المرور |
| `IRefreshTokenGenerator.cs` | توليد Refresh token |
| `IRequestOrigin.cs` | مصدر الطلب (IP) |
| `ISaveConflictDetector.cs` | كشف تعارض الحفظ والقيم المكررة |
| `ITemporaryPasswordGenerator.cs` | توليد كلمة مرور مؤقتة |
| `ITokenService.cs` | إصدار توكن الدخول |
| `IUserLock.cs` | قفل صف المستخدم |
| `UtcRange.cs` | نطاق تاريخ بـ UTC |

### `backend/src/Elmahata.Application/Activity/`
| الملف | الوصف |
|---|---|
| `ActivityActions.cs` | أسماء إجراءات سجل النشاط |
| `ActivityActor.cs` | منفذ العملية (مستخدم وفرع) |
| `ActivityEntityTypes.cs` | أنواع الكيانات في سجل النشاط |
| `ActivityEntry.cs` | سجل نشاط قبل الحفظ |
| `ActivityLogItem.cs` | عنصر سجل النشاط في الرد |
| `ActivityLogQuery.cs` | فلاتر قائمة سجل النشاط |
| `ActivityLogService.cs` | عرض سجل النشاط |
| `ActivityLogger.cs` | تسجيل النشاط مع العملية نفسها |
| `ActivityValues.cs` | تحويل القيم إلى JSON وحجب الأسرار |

### `backend/src/Elmahata.Application/Authentication/`
| الملف | الوصف |
|---|---|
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
|---|---|
| `PermissionCatalog.cs` | كتالوج الصلاحيات (140 صلاحية، المصدر الوحيد) |
| `PermissionDefinition.cs` | تعريف صلاحية |
| `PermissionListItem.cs` | صلاحية في قائمة العرض |
| `PermissionListService.cs` | عرض الصلاحيات |
| `PermissionService.cs` | حساب الصلاحيات الفعلية للمستخدم |
| `SystemRoles.cs` | أدوار النظام (Owner وCashier) |
| `UserAccess.cs` | صلاحيات المستخدم المحسوبة |

### `backend/src/Elmahata.Application/Branches/`
| الملف | الوصف |
|---|---|
| `BranchDetails.cs` | تفاصيل الفروع في الردود |
| `BranchErrors.cs` | أخطاء الفروع |
| `BranchReader.cs` | قراءة الفروع |
| `BranchRequests.cs` | طلبات الفروع |
| `BranchService.cs` | منطق الفروع |
| `BranchSnapshot.cs` | لقطة الفروع لسجل النشاط |

### `backend/src/Elmahata.Application/Common/`
| الملف | الوصف |
|---|---|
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
|---|---|
| `IdempotencyDecision.cs` | قرار منع التكرار |
| `IdempotencyOutcome.cs` | نتيجة فحص المفتاح |
| `IdempotencyService.cs` | حفظ المفاتيح وفحصها (7 أيام) |
| `IdempotentRequest.cs` | بيانات الطلب المحمي |
| `StoredResponse.cs` | الرد المحفوظ |

### `backend/src/Elmahata.Application/Numbering/`
| الملف | الوصف |
|---|---|
| `DefaultDocumentSequences.cs` | تسلسلات الترقيم الافتراضية لكل فرع |
| `DocumentNumber.cs` | الرقم الصادر مع نصه |
| `DocumentNumberFormat.cs` | صيغة الرقم (S-000001) |
| `IDocumentNumberService.cs` | واجهة إصدار الرقم التالي |

### `backend/src/Elmahata.Application/Printing/`
| الملف | الوصف |
|---|---|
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

### `backend/src/Elmahata.Application/Roles/`
| الملف | الوصف |
|---|---|
| `RoleErrors.cs` | أخطاء الأدوار |
| `RoleReader.cs` | قراءة الأدوار |
| `RoleRequests.cs` | طلبات الأدوار |
| `RoleResponses.cs` | ردود الأدوار |
| `RoleService.cs` | منطق الأدوار |
| `RoleSnapshot.cs` | لقطة الأدوار لسجل النشاط |

### `backend/src/Elmahata.Application/Security/`
| الملف | الوصف |
|---|---|
| `TokenClaims.cs` | أسماء Claims التوكن |

### `backend/src/Elmahata.Application/Settings/`
| الملف | الوصف |
|---|---|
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
|---|---|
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

### `backend/src/Elmahata.Application/Terminals/`
| الملف | الوصف |
|---|---|
| `TerminalDetails.cs` | تفاصيل الأجهزة في الردود |
| `TerminalErrors.cs` | أخطاء الأجهزة |
| `TerminalReader.cs` | قراءة الأجهزة |
| `TerminalRequests.cs` | طلبات الأجهزة |
| `TerminalService.cs` | منطق الأجهزة |
| `TerminalSnapshot.cs` | لقطة الأجهزة لسجل النشاط |

### `backend/src/Elmahata.Application/Time/`
| الملف | الوصف |
|---|---|
| `BusinessCalendar.cs` | يوم العمل بتوقيت القاهرة، والأسبوع يبدأ السبت |

### `backend/src/Elmahata.Application/Users/`
| الملف | الوصف |
|---|---|
| `UserErrors.cs` | أخطاء المستخدمين |
| `UserListQuery.cs` | فلاتر قائمة المستخدمين |
| `UserReader.cs` | قراءة المستخدمين |
| `UserRequests.cs` | طلبات المستخدمين |
| `UserResponses.cs` | ردود المستخدمين |
| `UserService.cs` | منطق المستخدمين |
| `UserSnapshot.cs` | لقطة المستخدمين لسجل النشاط |

### `backend/src/Elmahata.Domain/`
| الملف | الوصف |
|---|---|
| `Elmahata.Domain.csproj` | مشروع Elmahata.Domain |

### `backend/src/Elmahata.Domain/Activity/`
| الملف | الوصف |
|---|---|
| `ActivityLog.cs` | كيان سجل النشاط |

### `backend/src/Elmahata.Domain/Branches/`
| الملف | الوصف |
|---|---|
| `Branch.cs` | كيان الفرع |

### `backend/src/Elmahata.Domain/Common/`
| الملف | الوصف |
|---|---|
| `AuditableEntity.cs` | أعمدة التتبع الأربعة |
| `IBranchOwned.cs` | علامة عزل الفرع |
| `ISoftDelete.cs` | علامة الحذف المنطقي |
| `Money.cs` | قيمة مالية وتقريبها |

### `backend/src/Elmahata.Domain/Customers/`
| الملف | الوصف |
|---|---|
| `CustomerAccount.cs` | حساب عميل الموقع |
| `CustomerPasswordReset.cs` | استعادة كلمة مرور العميل |

### `backend/src/Elmahata.Domain/Idempotency/`
| الملف | الوصف |
|---|---|
| `IdempotencyKey.cs` | كيان مفتاح منع التكرار |

### `backend/src/Elmahata.Domain/Identity/`
| الملف | الوصف |
|---|---|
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

### `backend/src/Elmahata.Domain/Numbering/`
| الملف | الوصف |
|---|---|
| `DocumentSequence.cs` | كيان تسلسل الترقيم |
| `DocumentType.cs` | أنواع المستندات |

### `backend/src/Elmahata.Domain/Printing/`
| الملف | الوصف |
|---|---|
| `BarcodeLabelSettings.cs` | تفاصيل ملصق الباركود |
| `PrintProfile.cs` | كيان قالب الطباعة |
| `PrintingEnums.cs` | Enums الطباعة |
| `ReceiptSettings.cs` | تفاصيل الإيصال |
| `TerminalPrinter.cs` | طابعة جهاز كاشير |

### `backend/src/Elmahata.Domain/Settings/`
| الملف | الوصف |
|---|---|
| `AppSetting.cs` | كيان الإعداد |

### `backend/src/Elmahata.Domain/Shifts/`
| الملف | الوصف |
|---|---|
| `Shift.cs` | كيان الوردية |
| `ShiftStatus.cs` | حالة الوردية |

### `backend/src/Elmahata.Domain/Terminals/`
| الملف | الوصف |
|---|---|
| `Terminal.cs` | كيان جهاز الكاشير |

### `backend/src/Elmahata.Infrastructure/`
| الملف | الوصف |
|---|---|
| `DatabaseInitialization.cs` | ترحيل القاعدة (في التطوير) وتشغيل الـ Seeder عند الإقلاع |
| `DependencyInjection.cs` | تسجيل خدمات البنية التحتية |
| `Elmahata.Infrastructure.csproj` | مشروع Elmahata.Infrastructure |

### `backend/src/Elmahata.Infrastructure/Numbering/`
| الملف | الوصف |
|---|---|
| `DocumentNumberService.cs` | إصدار الرقم بـ UPDATE ... OUTPUT داخل المعاملة |

### `backend/src/Elmahata.Infrastructure/Persistence/`
| الملف | الوصف |
|---|---|
| `AppDbContext.cs` | سياق القاعدة وفلاتر الفروع |
| `ConnectionStringPolicy.cs` | حارس يرفض MARS |
| `DatabasePing.cs` | تنفيذ فحص اتصال القاعدة |
| `DesignTimeDbContextFactory.cs` | مصنع السياق لأوامر dotnet ef |
| `SaveConflictDetector.cs` | كشف تعارض التزامن والقيم المكررة (409) |
| `UserRowLock.cs` | قفل صف المستخدم داخل المعاملة |

### `backend/src/Elmahata.Infrastructure/Persistence/Configurations/`
| الملف | الوصف |
|---|---|
| `AuditConfigurations.cs` | إعداد جداول السجل ومفاتيح منع التكرار |
| `CustomerConfigurations.cs` | إعداد جداول حسابات العملاء |
| `IdentityConfigurations.cs` | إعداد جداول الهوية والصلاحيات |
| `OperationsConfigurations.cs` | إعداد الأجهزة والورديات |
| `OrganizationConfigurations.cs` | إعداد الفروع والإعدادات والترقيم |
| `PrintingConfigurations.cs` | إعداد جداول الطباعة |
| `SignInColumns.cs` | أعمدة الدخول المشتركة |

### `backend/src/Elmahata.Infrastructure/Persistence/Interceptors/`
| الملف | الوصف |
|---|---|
| `AppendOnlyGuard.cs` | منع تعديل أو حذف سجل النشاط |
| `AuditInterceptor.cs` | ملء أعمدة التتبع والفرع تلقائياً |
| `ChangeInspectionInterceptor.cs` | فحص التغييرات قبل الحفظ |
| `ClosedShiftGuard.cs` | منع تعديل الوردية المغلقة |

### `backend/src/Elmahata.Infrastructure/Persistence/Migrations/`
| الملف | الوصف |
|---|---|
| `20261128203941_InitialFoundation.Designer.cs` | بيانات Migration (تُولَّد تلقائياً) |
| `20261128203941_InitialFoundation.cs` | Migration: الجداول الأولية |
| `20261130044424_ActivityLogForeignKeys.Designer.cs` | بيانات Migration (تُولَّد تلقائياً) |
| `20261130044424_ActivityLogForeignKeys.cs` | Migration: مفاتيح سجل النشاط الأجنبية |
| `20261201183716_AddShiftListIndexes.Designer.cs` | بيانات Migration (تُولَّد تلقائياً) |
| `20261201183716_AddShiftListIndexes.cs` | Migration: فهارس قائمة الورديات |
| `20261202132400_AddPrintProfileNameIndex.Designer.cs` | بيانات Migration (تُولَّد تلقائياً) |
| `20261202132400_AddPrintProfileNameIndex.cs` | Migration: فريد اسم القالب |
| `AppDbContextModelSnapshot.cs` | لقطة النموذج الحالية (تُولَّد تلقائياً) |

### `backend/src/Elmahata.Infrastructure/Persistence/Seeding/`
| الملف | الوصف |
|---|---|
| `DatabaseSeeder.cs` | بيانات البداية: الفرع والصلاحيات والأدوار والإعدادات والصاحب |

### `backend/src/Elmahata.Infrastructure/Security/`
| الملف | الوصف |
|---|---|
| `JwtSettings.cs` | إعدادات Jwt:* |
| `JwtSettingsValidator.cs` | فحص إعدادات Jwt عند الإقلاع |
| `JwtTokenService.cs` | إصدار توكن HS256 |
| `Pbkdf2PasswordHasher.cs` | تشفير PBKDF2 |
| `RefreshTokenGenerator.cs` | توليد Refresh token عشوائي وحفظ SHA-256 |
| `TemporaryPasswordGenerator.cs` | توليد كلمة مرور مؤقتة (12 حرفاً) |

### `backend/src/Elmahata.Infrastructure/Time/`
| الملف | الوصف |
|---|---|
| `SystemClock.cs` | تنفيذ الوقت (المكان الوحيد لقراءة الوقت) |

### `backend/tests/Elmahata.ArchitectureTests/`
| الملف | الوصف |
|---|---|
| `CodingRuleTests.cs` | اختبارات قواعد الكود: الوقت في SystemClock فقط، والتقريب في Money فقط، وغيرها |
| `ControllerConventionTests.cs` | اختبارات قواعد الـ Controllers (الأساس والمسارات والاعتماديات) |
| `Elmahata.ArchitectureTests.csproj` | مشروع Elmahata.ArchitectureTests |
| `LayerDependencyTests.cs` | اختبارات منع كسر اعتماديات الطبقات |
| `NamespaceTests.cs` | اختبارات كل نوع في Namespace مشروعه |
| `ValidationMessageTests.cs` | اختبارات رسائل التحقق بالعربية |

### `backend/tests/Elmahata.ArchitectureTests/Support/`
| الملف | الوصف |
|---|---|
| `CallScanner.cs` | ماسح استدعاءات للقواعد المعمارية |
| `Layers.cs` | تعريف الطبقات |

### `backend/tests/Elmahata.IntegrationTests/`
| الملف | الوصف |
|---|---|
| `ActivityLogTests.cs` | اختبارات عرض سجل النشاط وفلاتره |
| `ActivityRecordingTests.cs` | اختبارات تسجيل النشاط (الدخول والقفل وكلمة المرور) |
| `ApiDocumentationTests.cs` | اختبارات Swagger |
| `AuditPersistenceTests.cs` | اختبارات أعمدة التتبع والحراس على قاعدة حقيقية |
| `AuthEndpointsTests.cs` | اختبارات endpoints المصادقة |
| `AuthServiceTests.cs` | اختبارات خدمة المصادقة |
| `AuthorizationTests.cs` | اختبارات الصلاحيات على الـ endpoints |
| `BranchIsolationTests.cs` | اختبارات عزل الفروع (الاختبارات الأصلية) |
| `BranchSeparationTests.cs` | اختبارات عزل الفروع: كاشير فرع لا يرى فرعاً آخر والصاحب يرى الكل |
| `BranchTests.cs` | اختبارات إدارة الفروع |
| `BrowserSecurityTests.cs` | اختبارات ترويسات الأمان وCORS |
| `ClientVersionTests.cs` | اختبارات فحص إصدار العميل |
| `DatabaseResetTests.cs` | اختبارات تفريغ قاعدة الاختبار بين الاختبارات |
| `DatabaseSeederTests.cs` | اختبارات الـ Seeder |
| `DateHandlingTests.cs` | اختبارات معالجة التواريخ |
| `DocumentNumberServiceTests.cs` | اختبارات ترقيم المستندات (منها 50 معاملة متوازية) |
| `Elmahata.IntegrationTests.csproj` | مشروع Elmahata.IntegrationTests |
| `ErrorHandlingTests.cs` | اختبارات شكل الأخطاء وتعارض الحفظ |
| `HealthTests.cs` | اختبارات /health |
| `HttpCurrentUserTests.cs` | اختبارات المستخدم الحالي من الطلب |
| `IdempotencyTests.cs` | اختبارات منع تكرار العمليات |
| `KebabCaseRouteTests.cs` | اختبارات أسماء المسارات |
| `LogSettingsTests.cs` | اختبارات إعدادات السجلات |
| `LoggingTests.cs` | اختبارات السجلات بدون أسرار |
| `OwnerPasswordTests.cs` | اختبارات كلمة مرور الصاحب |
| `PermissionServiceTests.cs` | اختبارات حساب الصلاحيات |
| `PlatformQualityTests.cs` | اختبارات بوابات الجودة: كل endpoint محمي وأكواد الصلاحيات في الكتالوج |
| `PrintProfileLogoTests.cs` | اختبارات شعار قالب الطباعة |
| `PrintProfileTestBase.cs` | أساس اختبارات الطباعة والفروع (عملاء Staff وOwner) |
| `PrintProfileTests.cs` | اختبارات قوالب الطباعة |
| `RateLimitTests.cs` | اختبارات حدود الطلبات |
| `RoleManagementTests.cs` | اختبارات إدارة الأدوار |
| `SaveConflictDetectorTests.cs` | اختبارات كشف تعارض الحفظ |
| `SettingsTests.cs` | اختبارات الإعدادات |
| `ShiftHolderTests.cs` | اختبارات إغلاق ومنع تعطيل صاحب الوردية |
| `ShiftTestBase.cs` | أساس اختبارات الورديات |
| `ShiftTests.cs` | اختبارات الورديات |
| `StartupTests.cs` | اختبارات إقلاع التطبيق وفحص الإعدادات |
| `TerminalPrinterTests.cs` | اختبارات طابعات الأجهزة وإعداد الطباعة |
| `TerminalTests.cs` | اختبارات الأجهزة |
| `TestDatabaseGuardTests.cs` | اختبارات حارس اسم قاعدة الاختبار (_Test) |
| `UserManagementTests.cs` | اختبارات إدارة الموظفين |

### `backend/tests/Elmahata.IntegrationTests/Support/`
| الملف | الوصف |
|---|---|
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
| `TestDatabaseGuard.cs` | يرفض قاعدة لا ينتهي اسمها بـ _Test |

### `backend/tests/Elmahata.UnitTests/`
| الملف | الوصف |
|---|---|
| `Elmahata.UnitTests.csproj` | مشروع Elmahata.UnitTests |

### `backend/tests/Elmahata.UnitTests/Authorization/`
| الملف | الوصف |
|---|---|
| `PermissionCatalogTests.cs` | اختبارات كتالوج الصلاحيات |

### `backend/tests/Elmahata.UnitTests/Common/`
| الملف | الوصف |
|---|---|
| `CashAmountAttributeTests.cs` | اختبارات تحقق المبلغ النقدي |
| `MillimetersAttributeTests.cs` | اختبارات تحقق المقاس |

### `backend/tests/Elmahata.UnitTests/Domain/`
| الملف | الوصف |
|---|---|
| `LoginLockoutTests.cs` | اختبارات قفل الحساب |
| `MoneyTests.cs` | اختبارات Money |
| `PasswordPolicyTests.cs` | اختبارات سياسة كلمة المرور |
| `RefreshTokenTests.cs` | اختبارات الـ Refresh token |
| `ShiftTests.cs` | اختبارات كيان الوردية |
| `UserTests.cs` | اختبارات كيان المستخدم |

### `backend/tests/Elmahata.UnitTests/Fakes/`
| الملف | الوصف |
|---|---|
| `FakeClock.cs` | ساعة وهمية |
| `FakeCurrentUser.cs` | مستخدم حالي وهمي |
| `SuppressSaveInterceptor.cs` | تعطيل الحفظ لاختبار التتبع |

### `backend/tests/Elmahata.UnitTests/Identity/`
| الملف | الوصف |
|---|---|
| `AccountUnlockTests.cs` | اختبارات فك قفل الحساب |

### `backend/tests/Elmahata.UnitTests/Numbering/`
| الملف | الوصف |
|---|---|
| `DefaultDocumentSequencesTests.cs` | اختبارات تسلسلات الترقيم الافتراضية |
| `DocumentNumberFormatTests.cs` | اختبارات صيغة الرقم |

### `backend/tests/Elmahata.UnitTests/Persistence/`
| الملف | الوصف |
|---|---|
| `AppDbContextModelTests.cs` | اختبارات نموذج القاعدة والفلاتر |
| `AuditInterceptorTests.cs` | اختبارات AuditInterceptor |
| `ConnectionStringPolicyTests.cs` | اختبارات حارس MARS |
| `GuardInterceptorTests.cs` | اختبارات حراس الحفظ (السجل والوردية المغلقة) |
| `TestDbContext.cs` | سياق وحدات للاختبار |

### `backend/tests/Elmahata.UnitTests/Printing/`
| الملف | الوصف |
|---|---|
| `PrintLogoFileTests.cs` | اختبارات فحص الشعار |

### `backend/tests/Elmahata.UnitTests/Security/`
| الملف | الوصف |
|---|---|
| `JwtSettingsValidatorTests.cs` | اختبارات فحص إعدادات Jwt |
| `JwtTokenServiceTests.cs` | اختبارات توكن الدخول |
| `Pbkdf2PasswordHasherTests.cs` | اختبارات تشفير كلمات المرور |
| `RefreshTokenGeneratorTests.cs` | اختبارات توليد الـ Refresh token |
| `TemporaryPasswordGeneratorTests.cs` | اختبارات كلمة المرور المؤقتة |

### `backend/tests/Elmahata.UnitTests/Time/`
| الملف | الوصف |
|---|---|
| `BusinessCalendarTests.cs` | اختبارات يوم العمل والأسبوع |
| `SystemClockTests.cs` | اختبارات الساعة |

### `docs/`
| الملف | الوصف |
|---|---|
| `PROJECT-STATE.md` | حالة المشروع: المراحل والقرارات والبنود المفتوحة |
| `v4.pdf` | وثيقة المتطلبات v4 |

### `docs/adr/`
| الملف | الوصف |
|---|---|
| `0001-classic-sln.md` | قرار: ملف sln الكلاسيكي |
| `0002-application-depends-on-ef-core.md` | قرار: Application يعتمد على EF Core |
| `0003-test-database.md` | قرار: قاعدة الاختبارات (_Test) |
| `0004-manual-api-versioning.md` | قرار: إصدار الـ API يدوياً |
| `0005-stay-on-dotnet-8.md` | قرار: البقاء على .NET 8 |

### `docs/deploy/`
| الملف | الوصف |
|---|---|
| `ENV.md` | متغيرات البيئة في الإنتاج |
| `RUNBOOK.md` | دليل النشر والتشغيل |
| `backup.ps1` | نسخ احتياطي ورفع على Google Drive |
| `build-bundle.ps1` | بناء efbundle.exe |
| `restore-test.ps1` | اختبار استرجاع النسخة |

### `docs/deploy/sql/`
| الملف | الوصف |
|---|---|
| `01-app-login.sql` | حساب التشغيل بصلاحيات أدنى وDENY على ActivityLogs |

### `docs/erd/`
| الملف | الوصف |
|---|---|
| `ERD-01-Foundation.md` | ERD المجموعة 1 (الإصدار 5) |

### `docs/plans/`
| الملف | الوصف |
|---|---|
| `PLAN-01-Foundation.md` | خطة المجموعة 1 |

## 4. أين أضع ملفاً جديداً؟

| ما تضيفه | مكانه |
|---|---|
| كيان أو Enum جديد | `backend/src/Elmahata.Domain/<الوحدة>/` |
| خدمة أو طلبات وردود لوحدة جديدة | `backend/src/Elmahata.Application/<الوحدة>/` (Errors وRequests وDetails وReader وService) |
| إعداد جدول جديد أو Migration | `backend/src/Elmahata.Infrastructure/Persistence/Configurations/` ثم `dotnet ef migrations add` من `backend\` |
| Controller جديد | `backend/src/Elmahata.API/Controllers/` يرث `ApiControllerBase`، مع `<الوحدة>Registration.cs` في مجلد الوحدة بـ API |
| صلاحية جديدة | `PermissionCatalog.cs` فقط (المصدر الوحيد)، ثم `[HasPermission]` على الـ endpoint |
| اختبار وحدات | `backend/tests/Elmahata.UnitTests/<الموضوع>/` |
| اختبار تكامل | `backend/tests/Elmahata.IntegrationTests/` وفوقه `Support/` للأساسات |
| قرار معماري | `docs/adr/000N-<الاسم>.md` |
| إعداد بيئة جديد | `docs/deploy/ENV.md` |
