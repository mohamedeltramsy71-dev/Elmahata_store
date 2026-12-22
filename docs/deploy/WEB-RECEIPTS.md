# Verify a web wallet receipt

Review the actual wallet statement before approving a pending proof. POST the observed walletId, amount, and transferReference to /api/v1/web-admin/proofs/{id}/approve with an Idempotency-Key and the WebPaymentProofs.Approve permission. Approval verifies these fields against the proof and requires active branch finance and a live wallet.

One approved reference per wallet creates one WebReceipt credit. An amount above the current order total or verified after closure creates an amount due back to the customer. Closure and approval of a cheaper repricing record any additional amount due. These obligations reduce the amount applied to the order. The owner response exposes received, due, and applied totals. Staff with WebPaymentProofs.View can list obligations by branch at GET /api/v1/web-admin/refunds.

Apply the migration before updating app login protections. Refund obligations track sums owed and are distinct from executed outgoing payments.
