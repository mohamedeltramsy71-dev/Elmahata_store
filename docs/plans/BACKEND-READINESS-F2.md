# Backend readiness F2 - SQL injection boundaries

- Baseline: 73a4db6313708c4ebe42260aa63f22a1c5aff17d (F1 PR #132 merged).
- Reviewed raw SQL call sites in the production layers: DatabasePing uses a constant SELECT 1; DocumentNumberService uses a constant update command with typed branch, document type and year parameters. EF row locks use FormattableString APIs, including the serial value; SupplierBalanceLock uses SqlQuery<int> and FinanceRowLocks uses FromSqlInterpolated. Preserve lock order and transaction semantics.
- Catalog filters use LINQ expressions with bound values; WebCatalogDiscovery checks the sort enum and selects fixed LINQ ordering expressions. No runtime dynamic SQL construction was identified in the reviewed call sites.
- Add compiled call-site inventory of raw EF and direct ADO.NET entry points, plus SQL Server literal-value lock and API sort allowlist regressions. This guard detects new listed call sites, not all possible data flow or changes inside approved methods. Migration SQL and deployment scripts require separate review under G. No production code, package, schema or contract changes.

## Release regression tests

- Architecture: 14/14 passed; 0 failed, 0 skipped.
- Unit: 454/454 passed; 0 failed, 0 skipped.
- Integration: 1195/1195 passed; 0 failed, 0 skipped.
- Focused SQL boundary checks: 2/2 passed (included in full integration count).
