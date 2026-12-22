# Fulfill a web order

Use GET /api/v1/web-admin/orders/{id}/fulfillment-lines to see the price line IDs, quantities, and serial requirements. POST /api/v1/web-admin/orders/{id}/confirm with WebOrders.Approve and an Idempotency-Key. List selectable units at GET /api/v1/web-admin/orders/{id}/fulfillment-lines/{priceLineId}/units and supply the exact product unit IDs for each serial-tracked price line.

Confirmation consumes the current reservation and issues the goods. It captures actual cost and serial net shares, then creates one ready SH shipment. Verified payments determine the prepaid amount and the remaining COD. A changed tariff returns a proposal for the owner's approval before fulfillment.

Apply the migration before updating the app login protections. Confirmation, inventory, benefits, document numbering, and shipment creation use one transaction.
