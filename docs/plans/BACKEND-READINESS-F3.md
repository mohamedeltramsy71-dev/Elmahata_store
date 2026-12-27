# Backend readiness F3 - Execution boundaries

- Baseline: f3baa8c2754d8903a4c9529f106687d3fc758f34 (F2 PR #133 merged).
- Reviewed production process and dynamic execution calls; the fixed typed PrintProfileMapping projection is compiled from developer-owned expression code. No user-controlled OS command execution identified. Add a compiled call-site guard for selected execution APIs; this is not a general data-flow or dependency analysis.
- Reject formulas in spreadsheet headers and imported columns before evaluating cell values. Plain text and ignored extra data columns retain their contract. Convert formulas to values before uploading. Preview returns formula_not_allowed and does not persist a batch. Existing saved previews are not retroactively invalidated; discard and re-preview pending files known to have used formulas.
- No package changes, schema changes or production database operations. Preserve NET 8 and EF Core 8.

## Release regression tests

- Architecture: 15/15 passed; 0 failed, 0 skipped.
- Unit: 454/454 passed; 0 failed, 0 skipped.
- Integration: 1199/1199 passed; 0 failed, 0 skipped.
- Focused formula boundary checks: 4/4 passed (included in full integration count).
