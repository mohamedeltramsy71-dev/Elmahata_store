# Delivered web returns

Use GET or POST /api/v1/web-admin/orders/{id}/returns with the internal web order ID. The GET requires WebReturns.View and accepts afterId for pagination. POST requires WebReturns.Create and an Idempotency-Key header.

- Submit a correctionKey UUID, a reason, and inspected lines with priceLineId, quantity, disposition, and serial pairs for serialized items. Use a fresh correction key for each return and keep it when retrying the same request. Web order fulfillment lines expose the priceLineId.
- Returns are available after confirmed delivery and follow the product policy saved on the order. The return period starts on the delivery business date. Sellable stock goes to Goods and damaged stock goes to Damaged.
- Each line uses the net price and cost captured at fulfillment. The saved net shares of the exact serial pairs determine serialized refunds. Prior returns consume the available quantity.
- A return can include deliveryFeeRefund up to the remaining delivery charge. Supply a deliveryRefundReason when refunding a positive delivery amount.
- The correction, inventory movements, benefit correction and refund due commit together. The shipment stays Delivered and its carrier ledger remains intact. The refund due records the amount to pay and makes no wallet or drawer movement.
