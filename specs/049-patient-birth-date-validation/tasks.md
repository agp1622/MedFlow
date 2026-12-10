# Tasks: Patient Birth Date Validation

## Phase 1: Backend

- [x] T001 Add `ValidateDateOfBirth` and call it in Create and Update in MedFlow.Api/Controllers/PatientsController.cs
- [x] T002 [P] Add `Patient.DobInvalid` (es/en) in MedFlow.Api/Localization/Messages.cs
- [x] T003 [P] Clamp `CalculateAge` at 0 in MedFlow.Core/Entities/Patient.cs

## Phase 2: Client

- [x] T004 [P] Add medflow-client/src/utils/dates.ts (`todayISO`, `MIN_BIRTH_DATE`, `isValidBirthDate`)
- [x] T005 Apply the rule and min/max to the new-patient form in medflow-client/src/pages/PatientsPage.tsx; add `patients.form.dobInvalid` (en/es)

## Phase 3: Tests and polish

- [x] T006 Add MedFlow.Api.Tests/PatientDateOfBirthTests.cs
- [x] T007 Run dotnet build, dotnet test, tsc and lint in medflow-client
