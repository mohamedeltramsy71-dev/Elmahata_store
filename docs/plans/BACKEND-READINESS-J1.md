# Backend readiness J1 - Serial stock-count movement batches

- Baseline: 3936d19869c0c93e1d9a7c059c3f5d2358baffb9 (I10 PR #151 merged).
- Send one stock move request per stock count line with missing serial units. Keep one ledger row per unit, the original source, reason, order and per-unit running quantity. Retain the existing row locks and caller transaction.
- Extend the multi-unit posting assertion for unit identities and ledger snapshots. The focused suite also covers the posting endpoint and concurrency cases. SQL command counts and latency have not been measured.
- I retains the I10 narrow search projection. Persistent Arabic normalization and backfill require approval, and SQL reads remain unmeasured.

## Release regression tests

- Architecture: 15/15 passed; 0 failed, 0 skipped.
- Unit: 466/466 passed; 0 failed, 0 skipped.
- Integration: 1207/1207 passed; 0 failed, 0 skipped.
- Focused stock count posting scenarios: 33/33 passed (included in full integration count).
