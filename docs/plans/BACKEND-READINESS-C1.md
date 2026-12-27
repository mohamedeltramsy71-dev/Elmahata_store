# Backend readiness C1 - strict JWT validation and authentication schemes

- Baseline: 5168891243bebe2d245cc0d2387a30f261c04bbe (B2 PR #121 merged).
- .NET 8 / SDK 8.0.421 / EF Core 8.0.34 preserved. No dependency, database schema or public response changes.
- Staff JWT explicitly uses JWT type, HS256, issuer, exact audience, signed token, nbf and exp, maximum 30-minute lifetime and no clock grace. Invalid claim shapes, oversized staff credentials and detailed bearer failures are rejected.
- Staff default/fallback and permission policies explicitly select JWT; customer routes select StoreCustomer. Customer identity extraction is scoped to its authenticated identity. Existing opaque customer and guest credentials retain their contracts.
- Four new regression tests cover invalid signed and unsigned tokens, the exact expiry boundary, guest/oversized bearer isolation and mixed principal identity handling.
- Existing valid issued JWTs retain their 30-minute lifetime and public claims. C1 does NOT yet bind staff JWT to a live refresh session: logout/password-change/reuse invalidation of staff access tokens is C2. Authorization and branch assignment review remains D. HTTPS/cookie/browser validation remains separate.

## Release regression tests

- Architecture: 13/13 passed; 0 failed, 0 skipped.
- Unit: 432/432 passed; 0 failed, 0 skipped.
- Integration: 1135/1135 passed; 0 failed, 0 skipped.
