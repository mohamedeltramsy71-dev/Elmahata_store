# Backend Readiness K3 — Service report history pages

- Baseline `797cd5d5939c1bce18f37ba5a5a660a24a8792d8` from PR #156. The K2 favorite-index trial saved about 4% of page reads and added two logical reads to each deletion. Keep the current favorites indexes.
- Combine top-up and closure history and apply the report's branch, machine lifetime, and day-status rules in SQL. Return the requested history page and a filtered count. The machine-code order follows the existing .NET comparer across database collations.
- Keep the period-wide limit checks, day-detail page and totals. The 50,000-row read limit and 5,000-row export limit still apply before status filtering. The export returns the complete filtered history within the export limit.
- Cover independent day and history pages, stable ordering of a closure correction and its top-up, an open machine with history, empty pages, unchanged totals, and export with paging parameters.
