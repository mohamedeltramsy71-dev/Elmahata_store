# Backend readiness I5 - Related catalog latency correction

- Baseline: 01d555f65e4d22216c9c67899254c70884cd5b66 (I3 PR #148 merged).
- I4 SQL Express benchmark compared becbc57 and 01d555f on synthetic data with 200 higher-ranked out-of-stock listings, 40 samples per revision per scenario, and matching payloads. Related p50 went from 166.305 to 786.085 ms, p95 from 199.303 to 899.688 ms. Restore the original single candidate load while retaining availability and ordering checks.
- Price page p95 went from 184.327 to 2713.709 ms and warrants independent investigation. The timings describe this local synthetic run. Repeat the benchmark after this correction before claiming a recovery.

## Release regression tests

- Architecture: 15/15 passed; 0 failed, 0 skipped.
- Unit: 466/466 passed; 0 failed, 0 skipped.
- Integration: 1207/1207 passed; 0 failed, 0 skipped.
- Focused catalog discovery scenario: 1/1 passed (included in full integration count).
