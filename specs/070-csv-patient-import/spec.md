# Feature Specification: CSV patient import

**Feature Branch**: `070-csv-patient-import`
**Issue**: Closes #71

## User Scenarios & Testing
### User Story 1 - Move my patients over from another system (P1)
A clinic uploads a CSV, maps its columns (auto-guessed from Spanish or English headers), sees a preview with per-row errors and possible duplicates, and imports only after confirming. Nothing is saved before that.

### User Story 2 - Duplicates are never overwritten (P1)
A row is a duplicate when its email matches an existing patient of the clinic (case-insensitive) or the first name, last name and birth date match (case and accents ignored), or when it repeats an earlier row of the same file. Duplicates are skipped by default; the user can explicitly approve a row to be created as a new patient. Existing patients are never changed. Repeats inside the file can never be approved.

### User Story 3 - Scoped and audited (P1)
Rows only ever create patients in the caller's clinic and each created patient gets an audit event (Change, Patient, field "import"). Receptionists may import but their clinical columns (blood type, condition, allergies, notes) are dropped, like in the normal patient form. Nurses cannot import.

### User Story 4 - Spanish template (P2)
A downloadable CSV template with Spanish headers and an example row (UTF-8 with BOM for Excel).

### Edge Cases
- Dates are day-first (10/03/1984 is 10 March) or ISO; years before 1900 and future dates are errors.
- Sex accepts Hombre, Mujer, Otro and English equivalents; blood type accepts A+, O-, APos and so on.
- Delimiter is guessed (comma, semicolon, tab); quoted fields and BOM are handled.
- At most 1000 rows and 2 MB per import.

## Requirements
FR-001 `POST /api/patients/import/preview` and `POST /api/patients/import` (PatientsWrite); FR-002 duplicate rules above; FR-003 audit per created patient; FR-004 client dialog with mapping, preview, approval of duplicates; FR-005 es/en strings and Spanish template.
