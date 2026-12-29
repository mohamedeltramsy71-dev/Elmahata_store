# Backend readiness J4 - Select catalog covers in SQL

- Baseline: 0d445eba7629fda7e04fa4377b0bc6a582770b59 (J3 PR #153 merged).
- Return at most one cover ID per selected listing using the current public-image visibility rules. Preserve listing-level cover priority, other marked covers, sort order and the ID tie-breaker. Keep a null cover for listings without a public image.
- Exercise initial cover selection, a staff cover change, fallback after removal, and cards without an image. The explicit gallery read continues to return its full image list.
- The query result is bounded by the listing count. SQL read volume and runtime latency remain unmeasured.

## Release regression tests

- Architecture: 15/15 passed; 0 failed, 0 skipped.
- Unit: 466/466 passed; 0 failed, 0 skipped.
- Integration: 1208/1208 passed; 0 failed, 0 skipped.
- Focused catalog cover scenarios: 2/2 passed (included in full integration count).
