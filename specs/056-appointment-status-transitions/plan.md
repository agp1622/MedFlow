# Implementation Plan

Branch `056-appointment-status-transitions`, issue #85.

- API: `AppointmentsController.CanTransition` plus `InvalidTransitionResult` used by UpdateStatus and Update; message `Appointment.InvalidTransition` (es/en).
- Client: two new row buttons in `AppointmentsPage`, i18n keys.
- Tests: `AppointmentStatusTransitionTests` (full table plus endpoint behaviour).
