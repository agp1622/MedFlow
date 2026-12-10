# Feature Specification: Date Input Boundaries

**Feature Branch**: `058-date-input-boundaries`
**Created**: 2026-12-10
**Status**: Implemented
**Input**: GitHub issue #86 - "[MEDIUM] Date Input Inconsistencies and Missing Boundaries"

## Clarifications

### Session 2026-12-10

- Q: What was already done? → A: Earlier work (#74, #75, #76, #77) already added limits and validation to birth date, appointment date-time, prescription issue date and invoice due date. This change finishes the remaining inputs.
- Q: Reusable zod validators (`zodDateNotFuture`, `zodDateFuture`) as the issue suggests? → A: Not added. The shared helpers in `utils/dates.ts` (`todayISO`, `isValidBirthDate`, `isNotInThePast`, new `addDaysISO`) already cover every case, and each form's existing zod rules stay in place; adding wrappers would be a second way to do the same thing.
- Q: Server changes? → A: None. This is picker limits only; the server rules already exist.

## Requirements *(mandatory)*

- **FR-001**: Prescription expiry picker MUST start the day after the chosen issue date.
- **FR-002**: Blocked date picker MUST start today (the API rejects past dates).
- **FR-003**: Insurance subscriber and intake birth dates MUST be limited to 1900-01-01..today; clinical onset date MUST NOT be in the future.
- **FR-004**: From/To filters (reports, audit log, vitals trends) MUST NOT allow From after To, and audit and vitals filters MUST NOT go past today.
