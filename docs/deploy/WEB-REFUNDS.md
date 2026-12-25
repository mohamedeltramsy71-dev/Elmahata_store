# Web refunds and refusal balances

The refunds list reports the original amount, payments, refusal offsets and the remaining amount. Use POST /api/v1/web-admin/refunds/{id}/pay only after confirming the cash was handed over or the wallet transfer actually happened. Include an Idempotency-Key header and the paymentKey UUID, amount, accountId, reference, and shiftId for a drawer. Keep the same payment key when retrying a payment.

A branch wallet must be active and funded. Drawer payments require the matching open shift and drawer access. Partial payouts reduce the same due. Each payout and its negative WebRefund money entry commit together. The cashbox's general reversal endpoint rejects this transaction kind.

Use GET /api/v1/web-admin/refusal-balances/{id} with the shipment return ID to review uncovered refusal costs. The owner can resolve a balance by sending a reason and a lateReceiptDueId for the same order, or sending the reason alone to waive the balance. Applying a receipt requires enough unpaid, unallocated money on that due. It reduces the amount repayable without another wallet posting or an unverified customer receivable. Previously closed web refusals are backfilled by the migration.

WebRefunds.View allows payment history and refusal-balance access. WebRefunds.Pay allows payout recording. WebRefunds.ResolveRefusal is owner-only. The existing refunds list uses WebPaymentProofs.View.
