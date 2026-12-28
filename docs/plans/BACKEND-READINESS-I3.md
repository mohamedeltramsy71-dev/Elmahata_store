# Backend readiness I3 - Catalog search projections

- Baseline: 57b3217816465cd301511e62fed15cc89462e261 (I2 PR #147 merged).
- Read only ranking fields for text discovery and suggestions. Hydrate published listing metadata for the selected page in the existing serializable transaction and restore ranked order.
- Verify search order, suggestion slugs, and hydrated description and brand. Persistent normalization, SQL text candidate filtering and before/after performance measurement remain open.

## Release regression tests

- Architecture: 15/15 passed; 0 failed, 0 skipped.
- Unit: 466/466 passed; 0 failed, 0 skipped.
- Integration: 1207/1207 passed; 0 failed, 0 skipped.
- Focused catalog discovery scenario: 1/1 passed (included in full integration count).
