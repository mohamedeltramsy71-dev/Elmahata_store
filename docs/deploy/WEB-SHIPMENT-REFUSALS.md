# Web shipment cancellation and refusal

Use the branch-scoped shipping API with an Idempotency-Key on every write.

- POST /api/v1/shipping-orders/{id}/cancel-web closes a Ready web shipment. Staff must have the parcel in the store. Stock and confirmed offer or coupon usage are corrected in the same transaction. Any applied prepayment becomes a refund due.
- For a dispatched shipment, record refusal and the actual carrier costs, receive the parcel, inspect it, and assign the refusal loss. Inspection uses the fulfillment's original price lines and the exact dispatched serial pairs. Record only matching pieces that have arrived. An incomplete inspection stays open.
- POST /api/v1/shipping-orders/{id}/confirm-web-return requires a complete inspection, confirmed carrier costs, and a loss assignment. Sellable items return to Goods. Damaged items and serials go to Damaged. The shipping return keeps the correction key.
- If the customer bears the refusal cost, the order's applied prepayment covers it up to the amount paid. Any unused prepayment becomes a refund due. The remaining charge appears on the return inspection for staff review. Refusal never posts COD collection or a wallet payout.

Both closure endpoints take a reason and require ShippingOrders.Approve and WebOrders.Approve.
