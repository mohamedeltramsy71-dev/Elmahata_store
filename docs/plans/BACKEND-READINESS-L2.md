# Backend Readiness L2 - Revalidate public catalog images

- Baseline `8a23a21c9fcfd3511f06e7c1a7a13e13ccacf44e`. L1 measured identical body sizes on the first and conditional request. The synthetic large JPEG returned 283,054 bytes and the PNG returned 797,624 bytes on each request.
- Serve public catalog files with `ETag` and `Cache-Control: public, no-cache`. Check branch and publication before returning a conditional 304. The matching validator query only selects the immutable media version, without reading the BLOB.
- A different upload has a different validator. The visible image route supports normal revalidation, and an old validator for an image that is no longer public returns 404. Staff images and payment proof routes keep their existing cache policy.
- In L1 the 1,280-pixel synthetic PNG grew from 797,624 to 1,328,544 bytes after resizing. Further encoding and resizing decisions need size and quality measurements.
