# Backend readiness N28 - Health probe rate budget

On main 9394b0d, N27 served 360 catalog reads and 30 guest checkouts with 30 replays at peak. SQL reconciled 30 orders, attempts, keys and holds. Recovery then received a storefront HTTP 429 and the next readiness probe also returned 429. The global fixed-window limit uses a shared per-address budget of 300 requests per minute by default.

Use a separate per-address partition for the explicit liveness and readiness endpoints. Both probes still share a fixed-window budget with the existing configured general limit. The legacy health alias retains its existing partition and response contract. The test saturates the application budget, verifies both probes still respond, then verifies that the probe budget also rejects excess requests with Retry-After.

This change leaves the storefront rate limit in force. For a single-address staged load test, evaluate storefront throttling and recovery separately from readiness.
