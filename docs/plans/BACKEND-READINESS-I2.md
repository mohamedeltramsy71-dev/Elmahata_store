# Backend readiness I2 - Catalog search and price sorting

- Baseline: 918f85b68023b002539029d7ebfada03790aa15d (I1 PR #146 merged).
- Compute effective prices with existing promotions and apply variant price bounds before paging. Load stock and cover images for the selected page.
- Tokenize the normalized Arabic query once and fast-path title matches while preserving exact-first and fuzzy-fallback ranking.
- Verify promotion prices, bounds, page counts, stock and covers. Runtime latency and database IO were not measured by these functional tests.

## Release regression tests

- Architecture: 15/15 passed; 0 failed, 0 skipped.
- Unit: 466/466 passed; 0 failed, 0 skipped.
- Integration: 1207/1207 passed; 0 failed, 0 skipped.
- Focused catalog discovery scenario: 1/1 passed (included in full integration count).
