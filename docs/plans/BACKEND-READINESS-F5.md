# Backend readiness F5 - Upload boundaries

- Baseline: 4151d4bf98e8ff6aefcfd1cebe5cc600a1a35597 (F4 PR #135 merged).
- Shared bounded image container preflight across catalog, proof, logo and supplier identity; static PNG/JPEG/WebP as appropriate. CRC, PNG expanded scanline size, frame dimensions, byte limits and no animation. Native proof rendering checks dimensions before rendering; preflight is not a full image decoder or proof of native safety. Previously stored malformed logos may require replacement; no data rewrite. Synthetic signature-only fixtures replaced with real images, preserving size and authorization assertions.
- Excel ZIP entry count, individual and total expanded sizes are checked before ClosedXML parsing; total HTTP upload bounded. These are resource limits, not a full XLSX schema validator. Large files must be split. Payment proof storage and owner isolation preserved; no packages, migrations or production database changes.

## Release regression tests

- Architecture: 15/15 passed; 0 failed, 0 skipped.
- Unit: 464/464 passed; 0 failed, 0 skipped.
- Integration: 1203/1203 passed; 0 failed, 0 skipped.
- Focused upload/logo/proof checks: 14/14 passed (included in full integration count).
