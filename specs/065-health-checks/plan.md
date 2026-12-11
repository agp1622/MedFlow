# Implementation Plan

Branch `065-health-checks`, issue #66 part 1.

- `Services/BackgroundJobMonitor.cs`: monitor, `BackgroundJobsHealthCheck`, `DatabaseHealthCheck`, `HealthResponse` writer.
- Reminder and status maintenance services report success and failure (optional ctor arg).
- `Program.cs`: register checks, map `/health` and `/health/ready`.
- README health section; tests `HealthCheckTests`.
