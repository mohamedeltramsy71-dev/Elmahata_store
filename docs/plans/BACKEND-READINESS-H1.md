# Backend readiness H1 - Pending payment proof

- Baseline: 09674ef01f85da7ddb9f179feb63112c5c7c9c6d (G3 PR #139 merged).
- Confirming a web order with a pending proof returns 409 after taking the order write lock. The existing reservation expiry applies. Once reviewed, fulfillment uses only approved applied amounts. The historical late-receipt path remains covered.

## Release regression tests

- Architecture: 15/15 passed; 0 failed, 0 skipped.
- Unit: 466/466 passed; 0 failed, 0 skipped.
- Integration: 1207/1207 passed; 0 failed, 0 skipped.
- Focused checkout and fulfillment scenario: 1/1 passed (included in full integration count).
