# Implementation Plan: Appointment Past-Date Validation

Branch `050-appointment-past-date-validation`, issue #75.

- API: `AppointmentsController` Create/Update call `IsInThePast` (12h tolerance) and return `PastDateResult()` (ValidationProblemDetails, key `scheduledAt`, message `Appointment.PastDate` in `Messages.cs`, es/en).
- Client: `utils/dates.ts` gains `nowLocalDateTime` and `isNotInThePast`; `AppointmentsPage` zod refine plus `min` on the input; i18n `appointments.pastDate`.
- Tests: `AppointmentPastDateTests`; `WaitlistTests` now seeds its past appointment directly in the database.
