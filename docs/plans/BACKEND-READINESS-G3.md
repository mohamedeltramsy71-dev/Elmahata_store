# Backend readiness G3 - Backup and restore rehearsal

- Baseline: 1964f4f74f9c6b3604c3db7f554f77a551aee844 (G2 PR #138 merged).
- On a synthetic Group 8 fixture: verified a copy-only backup with checksums, restored to a new database, ran CHECKDB, verified migrated data and migration history, re-ran migrations and checked runtime grants plus reconciliation scripts 02 through 06. The Service backlog is operational output. Inspect the protected deployment runbook for real backup encryption, retention and recovery checks.

## Release regression tests

- Architecture: 15/15 passed; 0 failed, 0 skipped.
- Unit: 466/466 passed; 0 failed, 0 skipped.
- Integration: 1207/1207 passed; 0 failed, 0 skipped.
- Focused backup and restore rehearsal: 1/1 passed (included in full integration count).
- The promotion reconciliation query quotes both LineNo column references for SQL Server.
- Finance (02), promotions (03), shipping (04), service operations (05), web (06): zero integrity rows on the restored fixture.
