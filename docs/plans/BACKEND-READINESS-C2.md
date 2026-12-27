# Backend readiness C2 - staff access-token session binding

- Baseline: 854f45fe0016a3fca4f746be3e9270e56cfebe9c (C1 PR #122 merged).
- .NET 8 / SDK 8.0.421 / EF 8.0.34 preserved. No package, migration or public response shape change.
- Staff JWT contains a signed sid (existing RefreshTokens primary key). Issued only after saving the session, inside the existing transaction. Each authenticated request checks that exact staff session belongs to the subject, is unrevoked, unreplaced and unexpired; then the existing active-user/permission check runs. No new cache, index or schema.
- Logout invalidates the matching JWT from the next authentication; rotation invalidates the previous JWT, refresh reuse invalidates all staff sessions, and password changes/reset/deactivation revoke existing sessions. Requests already in flight at revocation may finish.
- Existing JWTs without sid are deliberately rejected; clients must refresh using an active refresh token or sign in. Coordinate backend instance rollout; old instances do not enforce sid. No forced alteration of existing DB rows.
- Test setup seeds persisted sessions instead of bypassing authentication. Added regressions for logout, other-device isolation, rotation/reuse and password change; signed invalid/missing/cross-user sid rejected. One extra indexed existence query per authenticated staff request; production performance has not been measured.
- Customer opaque sessions unchanged. Cookie/Data Protection and remaining authentication checks are covered in subsequent parts.

## Release regression tests

- Architecture: 13/13 passed; 0 failed, 0 skipped.
- Unit: 433/433 passed; 0 failed, 0 skipped.
- Integration: 1138/1138 passed; 0 failed, 0 skipped.
