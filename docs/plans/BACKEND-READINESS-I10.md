# Backend readiness I10 - Restore narrow text search projection

- Baseline: 8c406b5ef835c7e7e522bb6d506171322a7f08f9 (I8 PR #150 merged).
- Restore the I5 implementation of WebCatalogDiscovery. Rank text matches using the narrow projection and load listing metadata for the selected page.
- I9 used 1,200 additional published listings with 900-character descriptions. The first three paired rounds completed with 60 samples per revision per scenario and all five payload hashes matching. The fourth pair is excluded because SQL Express reported that the PRIMARY filegroup could not allocate another page during I5 fixture setup.
- I5 versus I8 pooled ArabicSearch p50 was 25.00 versus 49.25 ms, with median process allocations of 3,230,952 versus 8,066,152 bytes. For CategorySearchPage2 p50 was 21.89 versus 41.07 ms, with median allocations of 3,183,008 versus 7,974,944 bytes. I8 was slower by median in all three paired rounds for both scenarios.
- I7 demonstrated an I8 latency advantage at the smaller synthetic scale. These results describe process allocations and local HTTP timings. SQL reads and production latency remain unmeasured.

## Release regression tests

- Architecture: 15/15 passed; 0 failed, 0 skipped.
- Unit: 466/466 passed; 0 failed, 0 skipped.
- Integration: 1207/1207 passed; 0 failed, 0 skipped.
- Focused catalog discovery scenario: 1/1 passed (included in full integration count).
