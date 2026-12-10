# Feature Specification: Appointment Status Transitions

**Feature Branch**: `056-appointment-status-transitions`
**Created**: 2026-12-10
**Status**: Implemented
**Input**: GitHub issue #85 - "[MEDIUM] Lack of Status Transition Logic for Appointments"

## Clarifications

### Session 2026-12-10

- Q: Which transitions are valid? → A: Pending and Confirmed visits can be confirmed, completed, marked no-show or cancelled (Confirmed cannot go back to Pending). Completed and NoShow can be swapped to correct a mistaken click. Cancelled is final: book a new visit instead. Setting the same status again is a harmless no-op.
- Q: Does a visit have to be in the past to be completed or no-show? → A: No. Times carry no timezone, so a time check would misfire, and staff sometimes close a visit early.
- Q: Which endpoints? → A: Both `PATCH /api/appointments/{id}/status` and `PUT /api/appointments/{id}` (when its status field changes).

## Requirements *(mandatory)*

- **FR-001**: Invalid transitions MUST return a localized 400 keyed `status`.
- **FR-002**: The appointments list MUST offer "Mark as completed" and "Mark as no-show" on Pending and Confirmed rows for staff who can write.
- **FR-003**: Completed and no-show visits MUST then count in the dashboard and reports as before (no change needed there).
