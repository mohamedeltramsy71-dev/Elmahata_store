# Backend readiness J8 - Join grouped best-selling scores

- Baseline: f1dfd57d7cd2a4fe6c9009fc7b10511499555be8 (J4 PR #154 merged).
- Join the grouped net delivered sales scores to published listings for the unfiltered best-selling sort. Keep unsold listings with score zero and resolve equal scores by listing ID. Delivery dates and return deductions still come from the existing shared score query.
- Cover the zero-score tie before delivery, ranking after delivery and the next page through the public catalog endpoint. The text and price-filtered paths keep the existing score handling.
- J7 retained the existing title pagination and no title index is added. Page 50 read 21,918 to 21,929 pages in the original query without the index versus 21,854 to 21,862 with the probe and widened index. Updating 100 titles rose from 24 to 112 reads without the index to 424 to 474 with it. Both tested query shapes returned identical page payloads.
- The SQL Server translation was checked. Actual read volume and elapsed time for the best-selling query are not measured by the release tests.

## Release regression tests

- Architecture: 15/15 passed; 0 failed, 0 skipped.
- Unit: 466/466 passed; 0 failed, 0 skipped.
- Integration: 1208/1208 passed; 0 failed, 0 skipped.
- Focused best-selling scenarios: 2/2 passed (included in full integration count).
