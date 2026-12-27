# Backend readiness C4 - browser cookie boundaries and Data Protection

- Baseline: 639c45794960145786ef8fc10b0ed2810b526194 (C3 PR #124 merged).
- Preserved .NET 8 / SDK 8.0.421 / EF 8.0.34 and existing session, cookie, cart and order contracts. No schema or dependency changes.
- Reject untrusted browser origins before unsafe auth/store actions; existing cookie scope and client header remain required. Header-free native clients retain their contracts.
- Certificate validity reads the machine time once via Infrastructure SystemClock, in compliance with the architecture rule.
- The provider reads the final host configuration through DI and is resolved before seeding; the six startup regressions pass before the full integration suite.
- Production requires an explicit durable certificate-encrypted Data Protection ring. Testing defaults to an ephemeral ring. Restart and application isolation tests use synthetic certificate/key material.
- Existing cart consent and version checks remain; invalid customer credentials cannot fall back to the guest cart. Guest order access is retained.
- Deployment must supply the four documented DataProtection settings; real HTTPS, forwarding, browser cookie behavior, certificate rotation and recovery remain staging acceptance tasks.

## Release regression tests

- Architecture: 13/13 passed; 0 failed, 0 skipped.
- Unit: 435/435 passed; 0 failed, 0 skipped.
- Integration: 1150/1150 passed; 0 failed, 0 skipped.
