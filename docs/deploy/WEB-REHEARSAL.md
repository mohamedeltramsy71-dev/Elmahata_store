# Group 9 deployment rehearsal

Run Release tests against an independent SQL Server test database. The integration fixture migrates an empty database. The upgrade test builds a second disposable database at `AddServiceProviderSchema`, writes legacy data, verifies a checksummed backup, migrates forward, restores the backup and repeats the upgrade. A restored backup is the recovery path for an upgrade failure. Plan how to handle writes made after deployment before restoring any backup.

Run `docs/deploy/sql/06-group9-web-reconcile.sql` on a consistent restored copy or during a write pause. Expect zero rows. Investigate by issue, branch and entity ID. Run the Group 5–8 checks as well. The Group 9 script checks receipt and refund ledger movements, refunds applied against obligations, shipment and fulfillment links, and delivered return totals.

Apply `01-app-login.sql` as the migration operator after the latest migrations. The runtime user does not need to create tables or run migrations. The SQL test impersonates a disposable database principal and exercises the actual schema grant and history denials. In staging, connect with the actual runtime login and verify its grants, startup configuration and secret access.

The checkout integration test runs the same batch method used by the hosted expiry worker with the test clock. In staging, submit a held order with the configured hold window, allow the window and a one-minute worker tick to pass, and verify that the order expires, available stock increases once, and any accepted prepayment becomes a refund obligation. Verify the API worker can run after restarting the deployment.

Before production, repeat restore on the target SQL Server version with a protected backup, record elapsed time and reconcile the restored copy. Verify real mail, Google sign-in, media storage, and production Data Protection key persistence. These checks require the deployment environment.
