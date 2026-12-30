# Backend readiness M2 — Bounded order expiry cycles

A scheduled expiry cycle can read up to five batches of up to 100 due orders. It stops starting new work after 20 seconds, after a partial batch, or when a batch makes no progress. Each order is attempted once per cycle. The existing one-minute schedule and per-order transaction apply to every pass.

The M1 baseline on Local SQL Express processed 100 of 105 overdue reservations in 1,916.88 ms. The next manual pass processed the remaining five in 56.05 ms. The new integration scenario checks that a single cycle drains the same backlog and preserves a future reservation while skipping an order whose branch cannot be bound. It also checks that a later cycle retries the blocked order without another reservation release or expiry event for completed orders.
