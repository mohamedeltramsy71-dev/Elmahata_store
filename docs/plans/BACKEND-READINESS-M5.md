# Backend readiness M5 - Liveness and readiness probes

Use `/health/live` for a process probe. It returns only the application status and skips service dependency checks. Use `/health/ready` for a traffic readiness probe. It checks database connectivity with the existing five-second check timeout and returns `503` if the database check fails. `/health` keeps the same status codes and JSON fields as `/health/ready` for existing callers. These routes allow anonymous requests and return status fields only.

The M4 SQL Express benchmark completed five warmed rounds per revision. M2 cleared all 105 overdue orders in one cycle. The earlier release cleared 100 in the first cycle and five in the second. The median worker time was 1,618.64 ms with M2 and 1,492.76 ms before it. The benchmark preserved the active reservation and verified one expiry event per overdue order.
