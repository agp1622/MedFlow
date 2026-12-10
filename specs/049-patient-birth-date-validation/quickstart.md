# Quickstart: Patient Birth Date Validation

1. `dotnet test MedFlow.sln --filter "FullyQualifiedName~PatientDateOfBirth"`.
2. In the client, open New Patient: the date picker stops at today and 1900; typing a bad date shows the error.
3. `curl -X POST /api/patients` with a future `dateOfBirth` returns 400 with `errors.dateOfBirth`.
