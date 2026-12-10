# Implementation Plan

Branch `052-prescription-expiry-validation`, issue #76.

- API: `ValidateDates` in `PrescriptionsController` (DomainControllers.cs), messages `Prescription.IssuedInFuture` and `Prescription.ExpiryBeforeIssued` (es/en).
- Client: `rxSchema.superRefine`, `max` on the issue date input, error text under both inputs, i18n keys.
- Tests: `PrescriptionDateTests`.
