# Backend readiness H6 - Delivery address repricing

- Baseline: df364f3be1e5c622ae96c9cee76ac22cf95c5e41 (H5 PR #144 merged).
- Add an optional delivery destination to the existing staff requote. Require the active branch route for a changed governorate and explicit customer acceptance. Test route rejection, stock shortage rollback, replay and preservation of contact information and the original deadline.

## Release regression tests

- Architecture: 15/15 passed; 0 failed, 0 skipped.
- Unit: 466/466 passed; 0 failed, 0 skipped.
- Integration: 1207/1207 passed; 0 failed, 0 skipped.
- Focused delivery address and repricing scenario: 1/1 passed (included in full integration count).
