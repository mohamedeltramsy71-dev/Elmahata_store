# Backend Readiness K5 - Restore service report history

K4 compared the service report at `797cd5d5939c1bce18f37ba5a5a660a24a8792d8` and the K3 merge at `f9775cbde7d3c41b63f642afb992499c1710e272`. Both produced equivalent reports on 4,176 synthetic history rows. SQL Server Express returned the same measurements in both rounds.

| Scenario | SQL detail rows before | SQL detail rows at K3 | Logical reads before | Logical reads at K3 |
| --- | ---: | ---: | ---: | ---: |
| First history page | 4,176 | 25 | 538 | 1,707 |
| Deep history page | 4,176 | 25 | 538 | 1,707 |
| Deep page filtered to closed days | 4,176 | 25 | 538 | 20,482 |
| Page past the last result | 4,176 | 0 | 538 | 936 |

K3 also returned two scalar counts per request. In the closed-day case, the filtered count took 9,972 reads and the page took 10,042. Each read 9,804 pages from `ServiceDayClosures`. The result demonstrates the I/O cost of the K3 query shape under this fixture. Request latency, concurrency, and larger datasets were outside this benchmark.

Restore the prior bounded history reader and remove its K3-only database adapter and rank model. Keep the K3 integration assertions for independent paging, status filters, correction ordering, totals, and full export. The 50,000-row report read limit and 5,000-row export limit still apply.

Actual plans, statistics, TRX results and `summary.csv` are in `Elmahata-Readiness-K4-15e617e4c9694f4eb9427d989051a141\reports` under the Windows temporary directory.
