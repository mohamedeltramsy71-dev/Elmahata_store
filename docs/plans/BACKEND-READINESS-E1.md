# Backend readiness E1 - HTTPS and response headers

- Baseline: 6f687fa1dc56b38c99c1369ba8ff5249f29d5964 (D3 PR #128 merged).
- Review: native HTTPS redirection can pass through when a port cannot be discovered. The deployed pipeline now rejects remaining HTTP with a 400 https_required problem after the redirect middleware; the synthetic Testing host and Development are unaffected.
- The native HSTS policy is applied before security-header capture; preserve its value through exception handling for HTTPS, without overriding excluded hosts or adding HSTS on HTTP. Existing CSP, nosniff, frame DENY and no-referrer remain in force.
- Production test host with an isolated certificate and key ring verifies HTTPS success/401/403/404/500, sanitized errors, hidden Swagger, redirected HTTP, missing-port rejection and 429 headers. Existing browser, startup and documentation checks rerun.
- Production must not use Development or Testing. Health probes must use HTTPS directly or via a trusted TLS proxy. Actual certificates, public endpoints, AllowedHosts, trusted proxies, CORS and deployment topology need a separate review; TestServer does not prove real TLS or host configuration. No changes to .NET 8, EF model, business permissions or production data.

## Release regression tests

- Architecture: 13/13 passed; 0 failed, 0 skipped.
- Unit: 435/435 passed; 0 failed, 0 skipped.
- Integration: 1166/1166 passed; 0 failed, 0 skipped.
- Focused transport and startup checks: 31/31 passed (included in full integration count).
