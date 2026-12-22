# Ship and settle a web order

After fulfillment, dispatch the ready SH shipment and confirm collection through the shipping orders API. The order owner can see the shipping number, tracking reference and shipment status. A collection mismatch records a review event and leaves the shipment dispatched. A matching collection posts the COD and carrier fee once.

The carrier statement shows the W order number for linked web shipments and the S invoice number for cashier shipments. One carrier settlement can allocate to both sources in the same branch and company. It posts only the net transfer between the carrier and the store.

Shipment transitions and settlements take the source-document locks before shipment row locks. Existing shipping history without a web fulfillment link remains readable.
