# Backend readiness G2 - SQL transport

- Baseline: 43d7f95924273f46691111bc102e2b8e55d34822 (G1 PR #137 merged).
- Require mandatory or strict SQL encryption, verified certificates, no persisted security info and no LocalDB in deployed API hosts. Validate startup and new EF contexts. Local isolated tests remain supported. Transport-only host tests use an unreachable synthetic endpoint, not a live TLS server. Real certificate validation, migration identity configuration and network verification are deployment gates. No schema or package changes.

## Release regression tests

- Architecture: 15/15 passed; 0 failed, 0 skipped.
- Unit: 466/466 passed; 0 failed, 0 skipped.
- Integration: 1207/1207 passed; 0 failed, 0 skipped.
- Focused SQL transport checks: 16/16 passed (included in full integration count).
