# Feature Specification: Appointment Past-Date Validation

**Feature Branch**: `050-appointment-past-date-validation`
**Created**: 2026-12-10
**Status**: Implemented
**Input**: GitHub issue #75 - "[HIGH] Appointments Can Be Scheduled in the Past"

## Clarifications

### Session 2026-12-10

- Q: How strict is "past"? → A: Appointment times are timezone-less wall-clock values and the server clock is UTC, so a strict UTC comparison would reject same-day future visits for clinics west of UTC. The API rejects times more than 12 hours before the current UTC time; the form blocks anything earlier than now minus 10 minutes in the user's local time.
- Q: Can a past visit still be edited? → A: Yes. Notes and status changes (PATCH status) on a past visit stay allowed. Only moving the date to the past is rejected on update, and an unchanged date is accepted.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Staff cannot book into the past (Priority: P1)

Creating an appointment in the past is refused with a localized message in the form and in the API.

**Independent Test**: POST an appointment two days ago: 400 keyed `scheduledAt`. One an hour ahead succeeds.

**Acceptance Scenarios**:

1. **Given** the new-appointment form, **When** a past date-time is chosen, **Then** the picker limits it and the form shows an error.
2. **Given** a direct API call with a past time, **When** creating or rescheduling, **Then** 400 and nothing is saved or changed.
3. **Given** a visit that already happened, **When** its notes or status are updated, **Then** it succeeds.

## Requirements *(mandatory)*

- **FR-001**: Create MUST reject `scheduledAt` earlier than now minus 12 hours (UTC) with a localized 400 keyed `scheduledAt`.
- **FR-002**: Update MUST reject the same only when `scheduledAt` actually changes.
- **FR-003**: The form MUST validate and restrict the picker to now minus 10 minutes or later.
- **FR-004**: Status changes and notes on past visits MUST keep working.
