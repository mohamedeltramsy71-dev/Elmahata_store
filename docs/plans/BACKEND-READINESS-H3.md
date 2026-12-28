# Backend readiness H3 - Web shipping permissions

- Baseline: fc86f2ed9e010cc86dd7806b7519bd2c2be3c578 (H2 PR #141 merged).
- Require ShippingOrders.Approve and the independently granted Desktop permission ShippingOrders.CloseWeb for web shipment cancellation and return confirmation. Verify local shipping approval, branch isolation, web and cashier denials, and separation from refund payout, carrier settlement and COD collection.

## Release regression tests

- Architecture: 15/15 passed; 0 failed, 0 skipped.
- Unit: 466/466 passed; 0 failed, 0 skipped.
- Integration: 1207/1207 passed; 0 failed, 0 skipped.
- Focused website and POS shipping scenarios: 2/2 passed (included in full integration count).
