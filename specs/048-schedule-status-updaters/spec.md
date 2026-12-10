# Feature Specification: Schedule Overdue and Expiry Status Updaters

**Feature Branch**: `048-schedule-status-updaters` (built on the session branch `claude/project-thread-gjlnoo`)
**Created**: 2026-12-10
**Status**: Implemented
**Input**: GitHub issue #83 - "[HIGH] Background Status Updaters Are Implemented But Never Scheduled"

## Clarifications

### Session 2026-12-10

- Q: Run inside the reminder service or in its own service? → A: Its own small hosted service, so a reminder failure never blocks status upkeep (and vice versa).
- Q: When is an invoice overdue? → A: The day after its due date. Due dates are dates, so an invoice due today is still Pending until tomorrow.
- Q: Should an ExpiringSoon prescription be able to expire? → A: Yes. The old logic only expired Active prescriptions, so ExpiringSoon ones would have stuck forever once scheduled.
- Q: Does an expiring prescription still count as active on the dashboard? → A: Yes; the active count includes ExpiringSoon, and the expiring count is shown separately.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Overdue invoices show up without anyone touching them (Priority: P1)

A practice owner opens the dashboard and sees an accurate overdue-invoice count, because Pending invoices past their due date have been moved to Overdue automatically.

**Independent Test**: Seed a Pending invoice due yesterday, run the maintenance pass, observe status Overdue and the dashboard overdue count of 1.

**Acceptance Scenarios**:

1. **Given** a Pending invoice due before today, **When** the pass runs, **Then** it becomes Overdue.
2. **Given** a Pending invoice due today, with no due date, or in the future, **When** the pass runs, **Then** it stays Pending.
3. **Given** Paid, Cancelled, Draft or soft-deleted invoices past due, **When** the pass runs, **Then** they are untouched.

### User Story 2 - Prescriptions expire on their own (Priority: P1)

Prescriptions whose expiry date has passed become Expired, and those expiring within 30 days become ExpiringSoon, so staff do not treat expired prescriptions as active.

**Acceptance Scenarios**:

1. **Given** an Active or ExpiringSoon prescription past its expiry date, **When** the pass runs, **Then** it becomes Expired.
2. **Given** an Active prescription expiring within 30 days (including today), **When** the pass runs, **Then** it becomes ExpiringSoon.
3. **Given** Cancelled prescriptions or Active ones expiring later than 30 days, **Then** they are untouched.

### User Story 3 - It keeps running reliably (Priority: P2)

The pass runs at startup (catching up after downtime) and then every hour (configurable), repeating is harmless, and one failed pass never stops the service.

## Requirements *(mandatory)*

- **FR-001**: A hosted service MUST run the status pass at startup and then every `Maintenance:IntervalMinutes` (default 60; out-of-range values fall back to 60).
- **FR-002**: The pass MUST cover all clinics and exclude soft-deleted records.
- **FR-003**: The pass MUST be idempotent: a second run immediately after changes nothing.
- **FR-004**: A failure in one pass MUST be logged and MUST NOT stop later passes.
- **FR-005**: Status changes MUST stamp `UpdatedAt`.
- **FR-006**: The dashboard active-prescription count MUST include ExpiringSoon prescriptions.

## Success Criteria

- **SC-001**: After a pass, no Pending invoice with a due date before today and no Active/ExpiringSoon prescription past expiry remains.
- **SC-002**: No API, schema or client change is required.
