# Feature Specification: Searchable Patient Picker

**Feature Branch**: `057-patient-picker-search`
**Created**: 2026-12-10
**Status**: Implemented
**Input**: GitHub issue #84 - "[MEDIUM] Hardcoded 200 Patient Limit in Appointment & Billing Selection Modals"

## Clarifications

### Session 2026-12-10

- Q: Which screens? → A: New appointment, new prescription, new invoice and the waitlist add form, all four places the issue lists.
- Q: Server changes? → A: None. The existing `GET /api/patients?search=&pageSize=` already filters by name, email and condition.
- Q: How many results are shown? → A: The first 20 matches of what is typed (250 ms after the last keystroke). On the waitlist, patients already waiting are filtered out of the list.

## Requirements *(mandatory)*

- **FR-001**: Patient selection MUST NOT depend on a fixed list of 200: staff can find any patient by typing part of the name.
- **FR-002**: The picker MUST show the chosen patient with a clear button, and an empty-results message when nothing matches.
- **FR-003**: Existing form validation ("select a patient") MUST keep working.
