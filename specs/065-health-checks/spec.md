# Feature Specification: Health Endpoints and Background Job Monitoring

**Feature Branch**: `065-health-checks`
**Created**: 2026-12-11
**Status**: Implemented
**Input**: GitHub issue #66 (part 1) - "`/health` endpoint including the database, used by Azure and uptime checks" and visibility of failed background jobs.

## Clarifications

### Session 2026-12-11

- Q: Which endpoints? → A: `/health` (liveness, no dependencies) and `/health/ready` (database plus background jobs). Both are public and answer JSON with only check names and states; no exception text, connection strings or counts.
- Q: Status codes? → A: Database down is Unhealthy (503). A failing or stalled job (failed last pass, or no successful pass for three intervals plus a minute) is Degraded and still answers 200, because restarting the instance would not fix a job and the site still works; alerts watch the `status` field.
- Q: Out of scope? → A: Application Insights wiring, alert rules, a public status page and an incident process are Azure setup and process work that need Pavel's subscription; #66 stays open for them. Serilog's Application Insights sink package is already referenced.
- Q: Does adding the monitor break existing code? → A: The monitor is an optional constructor argument of the two background services, so direct unit tests keep working.

## Requirements *(mandatory)*

- **FR-001**: `GET /health` MUST return 200 with `Healthy` while the process runs.
- **FR-002**: `GET /health/ready` MUST include the `database` and `background-jobs` checks and return 503 when the database is unreachable.
- **FR-003**: A job failing or stalled MUST show as `Degraded` with 200 and recover after a successful pass.
- **FR-004**: Responses MUST NOT contain error details.
