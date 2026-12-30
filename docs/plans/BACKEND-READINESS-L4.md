# Backend readiness L4 — Catalog image variants

L3 measured smaller WebP payloads for synthetic JPEG and transparent PNG fixtures at 320, 640 and 1280 pixels wide. L4 generates these widths on new staff uploads when the source is wider and the encoded image is smaller. JPEG and PNG remain the accepted upload formats. Existing images continue to use their original URLs and receive no backfill.

The upload stores the original, its available variants and the listing link in one transaction. Removing a catalog image deletes its variants through the catalog-content foreign key. The migration adds a table and leaves existing rows in place.

Product detail and gallery responses expose the stored variant sizes in `images[].webpVariants` and `webpVariants` on the gallery items respectively. Request a listed width at `GET /api/v1/store/images/{id}/variants/{width}`. Use the original URL as the fallback. The public route applies the same branch and publication checks before serving the WebP or returning 304 with its own ETag.

Release verification covers the existing image and payment proof routes, variant generation, gallery metadata, original bytes, revalidation, hidden images, and cleanup on deletion. Apply the migration with the deployment migration account before deploying the API.
