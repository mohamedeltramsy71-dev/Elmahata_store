# Backend readiness D3 - branch and resource ownership

- Baseline: 643896fcbbbc21dc37ac60c3a78368fc216ea92f (D2 PR #127 merged).
- Reviewed branch filtering, current-user claims, staff JWT session validation, role and branch reassignment, WebStoreAccess and customer address, quote, order and payment-proof ownership paths. Existing tests include branch-scoped terminals, shifts, settings, templates, stock counts, imports and finance, plus guest/account ownership.
- Finding: staff access tokens carried the prior branch until expiry or refresh; the session check did not match the signed branch and type against the persisted staff identity. A cashier transferred by the owner could still use the old branch in a subsequent request.
- Fix: check the current persisted branch and user type in the active session query before accepting the principal. Reject a mismatch with 401. Refresh remains available and issues a token with the current branch. Owner and web-staff scope rules and business permissions are unchanged. Already-in-flight requests and separate database synchronization concerns are not covered by this request-start check.
- Tests: real login on two devices, owner branch reassignment, old terminal list and shift-open denial, refresh, selection of the new branch and no unauthorized shift. JWT validation now also rejects a validly signed but mismatched branch or staff type. D2 role-only fixture explicitly starts at its actual branch (previously a role edit implicitly assigned the main branch); original role grant and revoke assertions are preserved.
- Extend guest quote/order/payment-proof tests using a distinct guest with a known foreign identifier. Denied quote submit does not create an order or change reserved stock; denied proof upload does not create proof/media or money records. Account address mutation tests verify the original owner can still read the unchanged address and row version.
- No schema, package, permission catalog or business policy changes. No production DB changes. Representative regression evidence is not a guarantee that every object-level path across all 410 API routes is secure.

## Release regression tests

- Architecture: 13/13 passed; 0 failed, 0 skipped.
- Unit: 435/435 passed; 0 failed, 0 skipped.
- Integration: 1162/1162 passed; 0 failed, 0 skipped.
- Focused ownership and branch checks: 24/24 passed (included in full integration count).
