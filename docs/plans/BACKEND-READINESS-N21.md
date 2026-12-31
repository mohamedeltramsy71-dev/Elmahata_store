# Backend readiness N21 - Checkout stock and replay lock order

N18 captured a conversion deadlock on the StockLevels primary key. The N19 candidate moved the update lock ahead of the submission availability read. N20 then captured a cycle between StockLevels and the unique WebOrders submission key index.

Submission locks stock for the cart and selected extra before reading availability. It validates only the selected extra during submission. Quote preview and validation retain their existing alternatives. The lookup for a previous submission uses repeatable-read locking inside the serializable transaction, after WebRequestReplay claims the request key. Existing matches remain stable and an absent order lookup leaves no serializable key-range lock. Replay ownership filters and unique indexes still apply.

The N21 isolated LocalDB pilot verified 42 groups, including 36 measured groups. All 168 measured independent submissions succeeded on their first attempt with one order and one inventory hold each. Request p95 at 2, 4 and 8 simultaneous submissions was 71.97, 131.50 and 262.65 ms respectively, with zero timeouts.
