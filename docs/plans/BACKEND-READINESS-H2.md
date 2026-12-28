# Backend readiness H2 - Staff order details

- Baseline: e14644fae171bf4be96d40ba35fd04eb3386672a (H1 PR #140 merged).
- Add a branch-scoped GET for staff order details with WebOrders.View. Include line snapshots, reservation and status, payment aggregates and shipment COD. Keep customer contact and individual payment evidence outside this response.

## Release regression tests

- Architecture: 15/15 passed; 0 failed, 0 skipped.
- Unit: 466/466 passed; 0 failed, 0 skipped.
- Integration: 1207/1207 passed; 0 failed, 0 skipped.
- Focused checkout and fulfillment scenario: 1/1 passed (included in full integration count).
