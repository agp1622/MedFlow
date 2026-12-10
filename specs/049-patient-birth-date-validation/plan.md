# Implementation Plan: Patient Birth Date Validation

**Branch**: `049-patient-birth-date-validation` | **Date**: 2026-12-10 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `/specs/049-patient-birth-date-validation/spec.md` (GitHub #74)

## Summary

Add `ValidateDateOfBirth` to `PatientsController` (Create and Update), a localized message, an age clamp, and a
matching client rule and picker limits through a small shared `utils/dates.ts`.

## Technical Context

**Language/Version**: C# / .NET 8, TypeScript / React 18
**Storage**: N/A (no schema change, no migration)
**Testing**: xUnit with TestApiFactory; client `tsc` and ESLint

## Constitution Check

- I Git workflow: PR into `dev`, "Closes #74". Pass.
- II Layering: validation in the controller like the existing insurance checks; age clamp in the entity. Pass.
- III API contracts: same ValidationProblemDetails shape as existing 400s. Pass.
- V Simplicity: one method, one message, one util file. Pass.

## Project Structure

```text
specs/049-patient-birth-date-validation/
MedFlow.Api/Controllers/PatientsController.cs, MedFlow.Api/Localization/Messages.cs
MedFlow.Core/Entities/Patient.cs
medflow-client/src/utils/dates.ts (new), pages/PatientsPage.tsx, i18n/resources/en.ts + es.ts
MedFlow.Api.Tests/PatientDateOfBirthTests.cs (new)
```
