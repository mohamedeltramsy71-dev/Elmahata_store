# Submit a web order

Send the current checkout quote ID to POST /api/v1/store/orders with an Idempotency-Key and the same guest or customer identity that requested the quote. Use the X-Client-Type: web header with a guest cookie. Reuse the key for retries of the same quote.

The server validates the quote again and saves the pending order, pricing attempt, stock and benefit reservation, and replay result together. The order has a stable W number, an opaque public ID, and a hold deadline captured from the store settings at submission. A stale or previously accepted quote requires a fresh preview for a new order.

Read the order at GET /api/v1/store/orders/{id}. Its owner can see the frozen shipping and price details. Submit keeps the stock on hand and reserves its available quantity.
