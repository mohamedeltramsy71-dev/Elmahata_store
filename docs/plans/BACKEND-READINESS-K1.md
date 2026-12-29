# Backend Readiness K1 — Favorites pagination

- Baseline `ff9b5cc47fc41a5e83aef7a55fee3adbd6550a28` from PR #155. J9 measured 3,051 and 3,627 logical reads for J8 at 7 and 90 days. The trial shipping index saved six reads in each window, so the shipping schema remains as merged.
- Add a paged customer favorites route that applies account, branch, and publication filters before the SQL row limit. The continuation uses the last returned addition timestamp and favorite ID.
- Keep the existing favorites array and add/remove contracts for current callers. Document the pagination response and request parameters for Angular.
- The integration scenario covers same-timestamp ordering, crossing a timestamp boundary, cursor use after deletion, hidden listings, missing authentication, bad requests, and account and branch isolation.
- The favorites index is a separate measurement decision. Compare page plans, logical reads, and insert/delete costs before changing the EF model.
