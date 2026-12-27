# Backend readiness C3 - customer authentication concurrency and proof expiry

- Baseline: 195400a086587a6a6ab2ea2aaae12b3719e9aeb8 (C2 PR #123 merged).
- .NET 8 / SDK 8.0.421 / EF 8.0.34 preserved. No packages, schema changes or public response changes.
- Existing customer authentication mutations lock the CustomerAccounts primary key before session/reset records; owner discovery is untracked and validation is repeated within the transaction. The existing replay policy revokes all sessions of the affected account, but never a different account. Active opaque access also rejects replaced sessions.
- Existing proof rules retained: both signup proofs, 20-minute expiry, one-time use and password reset revocation. Added expiry/replay, rotation/logout and concurrent refresh regression coverage.
- PBKDF2-SHA256 with 600,000 iterations, 16-byte random salt, 32-byte digest and fixed-time compare unchanged; added historical iteration compatibility and output-size tests. No weakening/automatic rehash.
- Forgot-password responses remain uniform, but delivery timing can differ; actual anti-enumeration timing and real Google/phone/email verification require staging measurement. Login cost and concurrency throughput have not yet been measured. C4 covers browser cookies, CSRF, Data Protection and cart identity transition.

## Release regression tests

- Architecture: 13/13 passed; 0 failed, 0 skipped.
- Unit: 435/435 passed; 0 failed, 0 skipped.
- Integration: 1142/1142 passed; 0 failed, 0 skipped.
