# Feature Specification: Prescription Date Validation

**Feature Branch**: `052-prescription-expiry-validation`
**Created**: 2026-12-10
**Status**: Implemented
**Input**: GitHub issue #76 - "[MEDIUM] Prescription Expiry Date Permitted Before Issued Date"

## Clarifications

### Session 2026-12-10

- Q: Can the issue date be in the past? → A: Yes (backdating a visit's prescription is legitimate). Only a date after tomorrow (UTC) is rejected, matching the one-day slack used for birth dates.
- Q: Update? → A: The update request carries no issue date, so the new expiry is checked against the stored issue date, and only when the expiry actually changes, so status or dosage edits on old records keep working.

## Requirements *(mandatory)*

- **FR-001**: Create MUST reject `expiryDate <= issuedDate` with a localized 400 keyed `expiryDate`.
- **FR-002**: Create MUST reject an `issuedDate` after tomorrow (UTC) with a 400 keyed `issuedDate`.
- **FR-003**: Update MUST reject a changed `expiryDate` that is not after the stored issue date.
- **FR-004**: The new-prescription form MUST show the same rules and limit the issue date picker to today.
