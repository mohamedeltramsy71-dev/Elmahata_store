# Backend readiness A2 - package compatibility

- Baseline: 1704d6f29425d0263657675efa4ac51ab563870c (A1: 1,565 passed; zero warnings, vulnerabilities reported: zero).
- Platform unchanged: .NET 8, SDK 8.0.421/latestPatch, EF Core and EF tool 8.0.34.
- SqlClient 5.1.9 -> 6.1.8 (LTS; direct Infrastructure reference). The 5.1 driver line is out of support; 6.1 supports net8.0.
- QuestPDF 2026.9.1 -> 2026.9.2; Microsoft.NET.Test.Sdk 17.14.1 -> 17.14.2 (patch updates).
- Release build passed; no EF model changes. NuGet audit reported zero vulnerable package entries.

## Test results

- Architecture: 13/13 passed; 0 failed, 0 skipped.
- Unit: 424/424 passed; 0 failed, 0 skipped.
- Integration: 1128/1128 passed; 0 failed, 0 skipped.

## Remaining deprecations

- Microsoft.NETCore.Platforms 5.0.0: Other, Legacy. Review compatible parent upgrades; no unsupported framework upgrade or arbitrary transitive pinning.
- Microsoft.Testing.Extensions.Telemetry 1.9.1: Legacy. Review compatible parent upgrades; no unsupported framework upgrade or arbitrary transitive pinning.
- Microsoft.Testing.Extensions.TrxReport.Abstractions 1.9.1: Legacy. Review compatible parent upgrades; no unsupported framework upgrade or arbitrary transitive pinning.
- Microsoft.Testing.Platform 1.9.1: Legacy. Review compatible parent upgrades; no unsupported framework upgrade or arbitrary transitive pinning.
- Microsoft.Testing.Platform.MSBuild 1.9.1: Legacy. Review compatible parent upgrades; no unsupported framework upgrade or arbitrary transitive pinning.
- System.Collections.Immutable 6.0.0: Legacy. Review compatible parent upgrades; no unsupported framework upgrade or arbitrary transitive pinning.
- System.Security.AccessControl 5.0.0: Other, Legacy. Review compatible parent upgrades; no unsupported framework upgrade or arbitrary transitive pinning.

## Scope and residual risks

No application behavior, SQL schema, API contracts, security policies, or runtime target were changed. Remaining major upgrades (including xUnit/MTP) are separate compatibility decisions. .NET 8 remains out of support; see ADR-0005. CI and production verification remain separate.

References: https://learn.microsoft.com/sql/connect/ado-net/sqlclient-driver-support-lifecycle ; https://www.nuget.org/packages/Microsoft.Data.SqlClient/6.1.8 ; https://www.nuget.org/packages/QuestPDF/2026.9.2 ; https://www.nuget.org/packages/Microsoft.NET.Test.Sdk/17.14.2
