# Web operations and finance reports

The web dashboard shows live pending orders, approvals, pending payment proofs, parcels being returned or inspected, open refund dues, and unresolved refusal balances. The near-expiry count covers pending orders expiring within two hours.

The WebReports.View permission grants /api/v1/web-admin/reports/summary, /movement and /returns. The reporting date range uses the configured business calendar. Use from/to business dates or period/periodDate. Movement includes shipments with any fulfillment, dispatch, delivery, refusal, return confirmation or cancellation in the period. Returns lists approved post-delivery corrections. Use page and pageSize for these detail views.

Goods revenue and cost are recognized on confirmed delivery. Delivered returns reverse goods revenue and restored inventory carrying cost at correction approval, including damaged inventory recorded at its carrying cost. Goods with unknown cost are flagged and suppress contribution. Ready goods are staged. Dispatched goods awaiting delivery or physical return remain in transit at the period cutoff. Delivery fees are recognized on delivery and reduced by approved fee refunds. Refusal revenue recognizes only amounts kept from a prepayment or applied from a verified late receipt, at the corresponding closure or resolution date.

Wallet receipts and payouts are reported from the money ledger separately from sales. Confirmed COD is shown as a delivery amount and is neither a wallet receipt nor a carrier settlement. Refund dues, executed payouts, and late-receipt offsets are shown separately. The outstanding figure is calculated as of the period close.

The branch-wide finance profit report adds web net goods sales and web cost to its top-line amounts and includes web delivery fee refunds and recovered refusal charges. It already includes web shipping proceeds on delivery and web carrier expenses through the shipping ledger. Its category rows and cashier/category-filtered reports continue to represent cashier posting. The Web breakdown provides the website figures separately.
