# Fulfill a web order

Use GET /api/v1/web-admin/orders/{id}/fulfillment-lines to see the price line IDs, quantities, and serial requirements. POST /api/v1/web-admin/orders/{id}/confirm with WebOrders.Approve and an Idempotency-Key. List selectable units at GET /api/v1/web-admin/orders/{id}/fulfillment-lines/{priceLineId}/units and supply the exact product unit IDs for each serial-tracked price line.

Confirmation consumes the current reservation and issues the goods. It captures actual cost and serial net shares, then creates one ready SH shipment. If a proof is pending review, confirmation returns HTTP 409 with `web_order_payment_proof_pending`. The reservation stays subject to its existing expiry. Review each pending proof and retry with the same confirmation key and payload. Approved amounts applied to the order determine prepaid and remaining COD. A rejected proof contributes no payment. A changed tariff returns a proposal for the owner's approval before fulfillment.

Apply the migration before updating the app login protections. Confirmation, inventory, benefits, document numbering, and shipment creation use one transaction.
