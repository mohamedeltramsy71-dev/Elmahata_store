# Backend readiness L8 — Public category cache

The cache serves the public category list. The API resolves the active branch and current store-settings `rowversion` in SQL on each request. Each API instance keeps up to eight cached lists for one minute, keyed by branch and version. The admin category list continues to read from SQL and includes inactive entries. Public HTTP responses retain `Cache-Control: no-store`.

Category creation, edits, activation, and deactivation update the existing store-settings version in the same transaction. The update preserves the configured hold duration. Both API instances then use the committed version on their next request. Branches without store settings receive a version when their settings are created. Settings changes can also invalidate the category list. The change requires no schema migration.

L7 measured 250 visible categories over 20 repeated requests per variant on Local SQL Express. The settings lookup remained at four logical reads. A warm cache removed the one category query and its six logical reads.

| Variant | First request (ms) | Repeat median (ms) | Repeat SQL commands | Replayed logical reads |
| --- | ---: | ---: | ---: | ---: |
| Before | 215.48 | 3.94 | 2 | 10 |
| Cache | 230.72 | 2.08 | 1 | 4 |

These measurements describe the local test, including one first request per variant. Release coverage exercises category updates, rejected duplicate slugs, active-branch changes, and a disabled store across two API instances.
