# Backend readiness F4 - SSRF boundaries

- Baseline: 7adfabe5eac9893aaecdb1a35759ae229e3c3f83 (F3 PR #134 merged).
- The delivery URLs are server settings, not user fields. Require separate exact AllowedHost, HTTPS 443 and existing URL-shape validation for each enabled gateway, revalidated at use time. Deployments using enabled gateways must set AllowedHost; disabled integrations remain disabled.
- Direct SocketsHttpHandler disables redirects, cookies and automatic proxy use; resolves DNS, rejects nonpublic/mixed answers and connects to the validated IP with normal TLS verification. This is defense in depth, not a substitute for hosting egress firewall and DNS/routing verification. Gateway responses only consume headers and have bounded headers and timeouts.
- Google OIDC metadata and signing keys are restricted to fixed document URLs; 10-second request timeout, 1 MiB maximum buffered response. Tests use only synthetic responses and IP values; real provider reachability and contract require staging validation. No migration, package, API contract or production DB change.

## Release regression tests

- Architecture: 15/15 passed; 0 failed, 0 skipped.
- Unit: 459/459 passed; 0 failed, 0 skipped.
- Integration: 1202/1202 passed; 0 failed, 0 skipped.
- Focused Google metadata checks: 3/3 passed (included in full integration count).
