# Backend readiness N14 — Wrapped SQL lock conflicts

The N13 independent guest checkout pilot returned HTTP 500 during customer creation. SQL Server raised deadlock error 1205. EF Core wrapped the provider exception in DbUpdateException and InvalidOperationException, so the detector did not recognize the lock conflict.

Recognize SQL 1205 and 1222 through that wrapper and preserve the HTTP 409 lock_conflict contract from [ADR-0007](../adr/0007-lock-order-and-numbering.md). The caller retries with the original Idempotency-Key. The deadlock detector test covers both wrapped SQL shapes using a real SQL Server deadlock. The checkout regression checks that independent guest submissions and replay produce two orders, two attempts, two reservations and two completed request keys for two guests.

N14 verifies error classification and retry behavior. The lock cycle remains an investigation item.
