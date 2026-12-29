# Backend readiness I8 - Text search candidate cards

- Baseline: 5286f15a892a3938d68b182cc3b9b274f0c53572 (I5 PR #149 merged).
- For unpriced text search, read ranking fields and listing metadata together. Load variants, stock, and covers after selecting the page. Keep effective-price filtering and suggestions on their existing paths.
- The I7 SQL Express experiment used 60 samples per scenario and revision across three rounds, with five identical response payloads. Versus I5, ArabicSearch p50/p95 changed from 48.220/85.996 ms to 37.189/60.762 ms. CategorySearchPage2 changed from 49.765/88.261 ms to 34.282/61.886 ms. Median process allocations rose by about 1.7% and 1.0%, respectively.
- These results apply to the local synthetic catalog. The probe reads more listing metadata up front. Large catalogs, wide descriptions, and SQL read volume remain unmeasured.

## Release regression tests

- Architecture: 15/15 passed; 0 failed, 0 skipped.
- Unit: 466/466 passed; 0 failed, 0 skipped.
- Integration: 1207/1207 passed; 0 failed, 0 skipped.
- Focused catalog discovery scenario: 1/1 passed (included in full integration count).
