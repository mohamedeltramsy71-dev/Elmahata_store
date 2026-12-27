# Store pages, videos and contact

- Manage pages at /api/v1/web-admin/pages. The public /api/v1/store/pages lists published cards, and /pages/{slug} resolves their products against the live catalog. A page may select featured, cheapest, or best-selling items, optionally filtered by category and brand. The card can reuse an existing published catalog image. Best sellers count delivered units minus returned units for orders delivered in the period. The default period is 30 days. Pass salesDays between 1 and 365 to change the period at read time.
- Manage videos at /api/v1/web-admin/videos. Supply an HTTPS YouTube watch, short or embed link. Public /api/v1/store/videos returns the active videos in position and display order, their normalized URLs and their display duration in seconds.
- A store owner sets ContactMailbox and WhatsAppNumber at /api/v1/web-admin/settings/branches/{branchId}/contact. The WhatsApp number is normalized to international format. The contact destination must be a Gmail address.
- POST /api/v1/store/contact takes a random submissionId UUID, senderName, replyTo and body. Reuse submissionId to check an uncertain submission. GET /api/v1/store/contact/{submissionId} returns delivery status without the message text. Keep the UUID private.
- Configure WebContactDelivery:Endpoint as an HTTPS mail gateway and provide WebContactDelivery:BearerToken through deployment secrets if required. The gateway must enforce Idempotency-Key for safe retries and return success only when it accepts delivery. Retry a failed message through /api/v1/web-admin/contact/{id}/retry. A sending attempt can be reclaimed after five minutes. Verify the configured Gmail delivery end-to-end before launch.

- F1: Page titles, review comments and contact text remain plain text in persistence
  and decoded JSON. The API does not accept rich HTML; the web frontend and mail
  gateway must use context-safe rendering. See GROUP-09-ANGULAR-HANDOFF.md.
- Video URLs are generated exclusively from the validated eleven-character YouTube
  identifier. If a malformed identifier exists in legacy/external storage, both
  public and admin video listings omit it rather than generate a link. Investigate
  and repair such rows via authorized maintenance; this phase does not modify data.
