# Backend readiness J3 - Batch latest finance ledger lookups

- Baseline: 95d9f7d77f99f2bcb43f948530d8bae17fe686f6 (J1 PR #152 merged).
- Read the latest ledger entry by ID for each locked account in one SQL query. Keep branch scoping, lock order, the default balance for an empty ledger, validations and write transaction behavior.
- Verify that a transfer with a future entry on its destination fails before numbering and leaves both balances and ledgers unchanged.
- J2 benchmark evidence for J1 on local SQL Express. Across two runs per size, EF commands were 18 to 18 for one missing unit, 186 to 18 for 25, and 711 to 22 for 100. SQL round trips were 22 to 22, 214 to 22 and 814 to 26. All unit movement and balance assertions passed.
- No finance latency or SQL IO measurements are reported by this phase.

## Release regression tests

- Architecture: 15/15 passed; 0 failed, 0 skipped.
- Unit: 466/466 passed; 0 failed, 0 skipped.
- Integration: 1208/1208 passed; 0 failed, 0 skipped.
- Focused finance posting scenarios: 11/11 passed (included in full integration count).
