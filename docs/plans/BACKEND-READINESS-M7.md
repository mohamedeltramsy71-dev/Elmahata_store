# Backend readiness M7 - Confirmation and expiry at the reservation deadline

The SQL integration test releases the confirmation request and expiry worker together. It covers calls before and after the first order's deadline. An in-window order produces one fulfillment, shipment and stock issue. A past-due order rejects staff confirmation with `409` and records one expiry. The test replays the original candidate in a fresh worker scope and starts a new worker cycle to check that neither outcome is applied twice.

A later order on the same variant stays pending with one reserved unit in both cases. The test checks the two benefit reservations, physical stock, order transitions and shipment records.
