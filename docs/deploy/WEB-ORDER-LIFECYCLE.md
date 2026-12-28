# Pending web order lifecycle

Staff with WebOrders.View can list the review queue. Staff with WebOrders.Update can reject a pending order with a reason or create a new price proposal. Staff writes require an Idempotency-Key. The owner can cancel using the same authenticated store identity and an Idempotency-Key.

A changed price proposal releases the current hold. The owner reads the proposal in the order response and explicitly accepts its ID via POST /api/v1/store/orders/{id}/accept-quote. Approval validates the price, tariff and available quantity again. It creates a new attempt using the original W number and deadline.

The expiry worker scans up to 100 due orders per minute. Each expiry uses a separate transaction, so failed releases can be retried and a terminal order cannot release its stock twice.

Staff can propose a replacement delivery address through the existing
requote action. Supply `address` with `governorateId`, `city` and `address`.
A changed governorate uses the active branch route and its tariff. Changing
the delivery location clears the old postal code. Recipient name, phone,
WhatsApp and order lines are carried forward. If items or quantities need
to change, cancel and place a new order through the normal workflow.

The customer sees the proposed address alongside the recalculated total and
accepts the proposal by ID. Acceptance checks the route, price and stock
again and keeps the original reservation deadline. Failed acceptance leaves
the proposal pending and the accepted address intact. Any verified amount
above a newly accepted total becomes a refund due through the existing flow.
