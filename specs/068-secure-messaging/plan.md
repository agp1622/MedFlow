# Plan
- New `PatientMessage` entity (clinic scoped, one thread per patient) and migration `AddPatientMessages`.
- `MessagingService` owns validation, attachment storage, unread logic; `MessagesController` (staff) and portal endpoints use it.
- New permission `MessagesManage` (O, D, N) added to the matrix, its test table and the matrix doc.
- `messages` rate limit policy; audit kind `Message`.
- Client: shared `MessageThread` component, `MessagesPage`, portal section, dashboard unread card.
- Test note: `ClinicBackfillTests` now ignores tables created after the one-time clinic backfill.
