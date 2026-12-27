# Backend readiness E3 - Rate limiting and abuse protection

- Baseline: 4775a8c10c1b8013571ed1ebb2690742d7a19d91 (E2 PR #130 merged).
- Preserve the existing 5/30/300 early IP limits and shared login/proof/contact budget. Normalize mapped IPv4 addresses. Add a separate configurable 300/minute identity budget after authorization for validated staff and customer accounts, including optional customer auth in StoreCartController.
- Account key has separate staff/customer namespaces, no raw secrets, no IP/session component. 429 responses preserve the problem envelope and positive Retry-After, with no-store.
- Correct E2 CORS compatibility: the existing X-Order-Grant header is required for tracking/review requests; add explicit allowlist entry and preflight regression coverage.
- Counters remain process-local. No claim of multi-instance protection or measured capacity. Keep shared address limits and tune search, uploads, OTP and report/export workloads against isolated measurements before production. No package/model changes.

## Release regression tests

- Architecture: 13/13 passed; 0 failed, 0 skipped.
- Unit: 435/435 passed; 0 failed, 0 skipped.
- Integration: 1191/1191 passed; 0 failed, 0 skipped.
- Focused rate-limit and CORS checks: 18/18 passed (included in full integration count).
