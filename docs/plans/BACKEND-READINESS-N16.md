# Backend readiness N16 — Customer phone lookup locking

The N15 deadlock graph showed two checkout transactions in serializable isolation holding RangeS-S locks on the same gap in IX_Customers_NormalizedPhone. Both waited to convert to insert-range locks.

Use repeatable-read locking for the customer creation lookup inside a serializable transaction. The hint keeps the shared lock on a matching customer until the transaction completes. Missing phone numbers no longer acquire a serializable range lock for this lookup. The initial N16 run still reproduced SQL error 1205 for equivalent numbers. Acquire a SQL Server transaction-owned application lock on the normalized phone before the first lookup in serializable transactions. Equivalent numbers use one lock. Different numbers use different locks. A lock timeout or deadlock return code maps to the existing retryable conflict. The unique index and duplicate-insert handling still reconcile writes from other paths.

The tests verify different phones can be processed concurrently, equivalent phone numbers give a retryable conflict while the first transaction holds the lock and reuse the committed customer afterward, and matching active customers remain locked until commit. N14 remains the API contract for other SQL deadlocks and lock timeouts.
