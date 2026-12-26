# Backend readiness A3 - test dependency compatibility

- Baseline: fb845b074d72b00395519dddc6656fb3627ecfda (A2 PR #118 merged; 1,565 passed; zero warnings, vulnerabilities reported: zero).
- Platform unchanged: .NET 8, SDK 8.0.421/latestPatch, EF Core and EF tool 8.0.34. SqlClient 6.1.8, QuestPDF 2026.9.2 and Test SDK 17.14.2 preserved.
- xUnit v3 3.2.2 -> 4.0.4; Visual Studio adapter 3.1.5 -> 4.0.2. Both target .NET 8. Upstream requires the paired adapter to avoid missing results; MTP v1 has been replaced by v2. No test case, assertion, runner configuration or collection was changed.
- Release build passed; no EF model changes. NuGet audit reported zero vulnerable package entries.

## Test results

- Architecture: 13/13 passed; 0 failed, 0 skipped.
- Unit: 424/424 passed; 0 failed, 0 skipped.
- Integration: 1128/1128 passed; 0 failed, 0 skipped.

## Remaining deprecations

- System.Collections.Immutable 6.0.0: Legacy. Review compatible parent upgrades; no unsupported framework upgrade or arbitrary transitive pinning.

## Scope and residual risks

No production dependency, application behavior, SQL schema, API contract, security policy or runtime target was changed in A3. System.Collections.Immutable 6.0.0 comes via EF Core Design 8/Roslyn 4.5; keep it under the approved EF 8 constraint rather than force transitive overrides. Remaining unrelated major upgrades are not security fixes identified by this audit. .NET 8 remains out of support; see ADR-0005. CI and production verification remain separate.

References: https://xunit.net/releases/v3/4.0.4 ; https://xunit.net/releases/v3/4.0.0 ; https://xunit.net/releases/visualstudio/4.0.2 ; https://www.nuget.org/packages/xunit.v3/4.0.4 ; https://www.nuget.org/packages/xunit.runner.visualstudio/4.0.2
