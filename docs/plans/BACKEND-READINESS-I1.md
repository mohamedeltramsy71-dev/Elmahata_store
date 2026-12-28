# Backend readiness I1 - Related catalog suggestions

- Baseline: becbc57555e475b5629bc9c75eeb75f4fef1d806 (H6 PR #145 merged).
- Hydrate related listings in ordered SQL batches and stop once enough available products are found. Preserve category priority, featured rank, ID tie-breaking, exclusions and the existing availability calculation. Cover a matching item beyond the first batch and an exhausted candidate set. Runtime latency and database IO were not measured by these functional tests.

## Release regression tests

- Architecture: 15/15 passed; 0 failed, 0 skipped.
- Unit: 466/466 passed; 0 failed, 0 skipped.
- Integration: 1207/1207 passed; 0 failed, 0 skipped.
- Focused catalog discovery scenario: 1/1 passed (included in full integration count).
