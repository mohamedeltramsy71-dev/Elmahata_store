# Backend readiness G1 - SQL runtime permissions

- Baseline: f768fab8e010343ab07f811ce541a898b0929c81 (F5 PR #136 merged).
- SQL runtime provisioning rejects elevated role memberships, wrong mapping and database ownership. Deny migration history writes; verify effective permissions after all grants for 39 append-only tables, partial column denials, allowed mutable fields and DDL boundaries. Align WebOrderEvent with the EF append-only guard. Database-only test principal runs the actual grant and verification batches inside a rolled-back transaction; server login provisioning, real deployment credentials, TLS and backup/restore rehearsal remain separate checks. No migrations or production database changes.

## Release regression tests

- Architecture: 15/15 passed; 0 failed, 0 skipped.
- Unit: 464/464 passed; 0 failed, 0 skipped.
- Integration: 1205/1205 passed; 0 failed, 0 skipped.
- Encoding repair: verified every changed source against the intended SHA-256 before validation. Focused SQL permission checks: 8/8 passed (included in full integration count).
