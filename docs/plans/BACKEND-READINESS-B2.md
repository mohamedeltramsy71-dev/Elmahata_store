# Backend readiness B2 - startup configuration and rotation

- Baseline: 893185f4eaa7f1f922e71cf38b60107280c53aa4 (B1 PR #120 merged).
- .NET 8 / SDK 8.0.421 / EF Core 8.0.34 retained. No package or schema changes.
- Existing JWT/PII validation now runs before seeding. SQL syntax, server/database and MARS are validated without I/O.
- Configured gateways must use clean HTTPS URLs and valid optional bearer credentials; disabled gateways remain disabled. Runtime rechecks configuration and rejects redirects. Google client ID validated.
- Validation errors name settings, not values. Gateway logging redacts headers.
- Rotation procedure documented; no secrets displayed/rotated and no real provider contacted. Actual production checks and PII migration remain separate.

## Release regression tests

- Architecture: 13/13 passed; 0 failed, 0 skipped.
- Unit: 432/432 passed; 0 failed, 0 skipped.
- Integration: 1131/1131 passed; 0 failed, 0 skipped.
