# Web payment evidence

A customer or guest can attach evidence to their own live order at POST /api/v1/store/orders/{id}/payment-proofs. Send a multipart request with file, walletId, amount and transferReference, plus Idempotency-Key. Guest writes also require X-Client-Type: web. GET /api/v1/store/orders/{id}/payment-wallets lists active destinations for that branch. Proof metadata and rejection reasons are available from GET /api/v1/store/orders/{id}/payment-proofs.

WebPaymentProofs.View permits branch-scoped review at /api/v1/web-admin/proofs and private image retrieval at /api/v1/web-admin/proofs/{id}/image. WebPaymentProofs.Update permits rejection with a reason and an Idempotency-Key. A new submission can reuse a rejected transfer reference. Each decision has a separate append-only event.

The image is rendered into a fresh PNG before storage. Evidence upload and rejection create no wallet movement. Run the restricted app login script after applying the proof migration.
