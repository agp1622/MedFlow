# Plan
- `Clinic` gains profile columns, logo bytes and `OnboardingCompletedAt`; `Patient.IsSample`.
- `ClinicService` handles profile validation, logo and completion; `SampleDataService` adds/removes demo data.
- `ClinicController` endpoints (see contracts). Logo stored in the database (small, tenant-scoped, no file serving surface).
- Migration `AddClinicProfileAndSampleData` also sets existing clinics complete and Language to es.
- Client: `OnboardingWizard` overlay mounted in `AppLayout` for Owners; Staff page card to remove sample data; es/en strings.
