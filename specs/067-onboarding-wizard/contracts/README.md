# Contracts (all under /api/clinic)
- GET profile (any staff) / PUT profile (Owner) -> ClinicProfileDto; 400 `{errors}` on invalid input
- POST onboarding/complete (Owner) -> 204
- PUT logo (Owner, multipart `file`) -> 204 / 400; GET logo -> image bytes / 404; DELETE logo -> 204
- POST sample-data (Owner) -> `{samplePatients}`; DELETE sample-data (Owner) -> `{removed}`
- GET /api/clinic now includes `onboardingCompleted`
