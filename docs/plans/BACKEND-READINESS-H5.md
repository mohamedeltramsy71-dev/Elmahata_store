# Backend readiness H5 - My orders

- Baseline: c46992882ebbc58ba94a7fc22a864826d044e658 (H4 PR #143 merged).
- List orders for the signed-in customer and active store branch. Page newest first with an owned public UUID cursor. Cover account isolation, guest and staff denial, and pagination in the checkout journey.

## Release regression tests

- Architecture: 15/15 passed; 0 failed, 0 skipped.
- Unit: 466/466 passed; 0 failed, 0 skipped.
- Integration: 1207/1207 passed; 0 failed, 0 skipped.
- Focused account checkout and order listing scenario: 1/1 passed (included in full integration count).
