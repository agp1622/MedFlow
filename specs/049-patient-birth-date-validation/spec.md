# Feature Specification: Patient Birth Date Validation

**Feature Branch**: `049-patient-birth-date-validation`
**Created**: 2026-12-10
**Status**: Implemented
**Input**: GitHub issue #74 - "[HIGH] Missing Date Validation on Patient Birth Date (Backend & Frontend)"

## Clarifications

### Session 2026-12-10

- Q: What range is valid? → A: 1900-01-01 up to today, matching the existing intake-form and insurance-subscriber rules.
- Q: Timezone? → A: The server clock is UTC, so the API accepts up to tomorrow's UTC date to avoid rejecting a newborn registered by a clinic east of UTC. The client uses the user's local today.
- Q: What about existing records with a bad date? → A: They are not rewritten. Age is clamped to 0 so no negative age is shown, and saving the patient requires correcting the date.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Staff cannot register an impossible birth date (Priority: P1)

When creating or editing a patient, a date of birth in the future or before 1900 is refused with a clear localized message, in the form and in the API.

**Independent Test**: POST a patient with a future date and with 1899-12-31: both return 400 naming `dateOfBirth`. A date of today or 1900-01-01 succeeds.

**Acceptance Scenarios**:

1. **Given** the new-patient form, **When** a future date is entered, **Then** the date picker limits it and the form shows an error instead of submitting.
2. **Given** a direct API call with a future or pre-1900 date, **When** creating or updating, **Then** it returns 400 with a message in the requested language and nothing is saved.
3. **Given** a newborn born today, **When** registered, **Then** it succeeds with age 0.

### User Story 2 - Ages are never negative (Priority: P2)

A record that already holds a future date shows age 0, not a negative number.

## Requirements *(mandatory)*

- **FR-001**: Create and update MUST reject a date of birth after tomorrow (UTC) or before 1900-01-01 with a localized 400 keyed `dateOfBirth`.
- **FR-002**: The new-patient form MUST restrict the picker to 1900-01-01..today and validate the same range.
- **FR-003**: Patient age MUST never be negative.
- **FR-004**: Valid dates, including 1900-01-01 and today, MUST keep working unchanged.

## Success Criteria

- **SC-001**: No request through the patient API can store a birth date outside the range.
- **SC-002**: No schema or response-shape change.
