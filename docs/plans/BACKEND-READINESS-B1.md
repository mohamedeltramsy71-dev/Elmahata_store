# Backend readiness B1 - Git and publish boundaries

- Baseline: a3891ece7745b3073270fa268e6a47d707ec1341 (A3 PR #119 merged).
- .NET 8 / SDK 8.0.421 / EF 8.0.34 unchanged; no dependencies or migrations changed.
- Tracked private-looking filenames: zero; ignore probes passed. Existing redacted full-history Gitleaks CI guard retained; fresh scan evidence is required from the PR.
- Private filename exclusions and synthetic publish-safety check added to CI. Fresh Release output contained base appsettings.json and API assembly, with no forbidden filenames.
- No secret values read, copied, printed or rotated; no history rewrite. Filename checks do not replace content scanning or managed secrets.
- All environment-specific appsettings are deliberately excluded from new publishes; operators must supply overrides externally.
- B2: provider startup checks and rotation procedures.

## Release regression tests

- Architecture: 13/13 passed; 0 failed, 0 skipped.
- Unit: 424/424 passed; 0 failed, 0 skipped.
- Integration: 1128/1128 passed; 0 failed, 0 skipped.
