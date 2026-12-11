# Feature Specification: Clinic-wide Two-step Verification Requirement

**Feature Branch**: `064-require-two-factor`
**Created**: 2026-12-11
**Status**: Implemented
**Input**: GitHub issue #69 (part 3) - "Option to require 2FA for a clinic (mandatory for owners/admins)".

## Clarifications

### Session 2026-12-11

- Q: Opt-in or mandatory? → A: An Owner can turn on "Require two-step verification for all staff" for the clinic. It is opt-in, not forced for every Owner by default: forcing it would lock out every existing clinic on deploy. Making it the default for new clinics is a product decision left to Pavel.
- Q: Can an Owner lock themselves out? → A: No. Turning the requirement on needs the Owner's own account to have two-step verification already (400 otherwise).
- Q: What can a staff member without it do? → A: Only what is needed to comply: `GET /api/clinic` (to learn the requirement and their role) and the `/api/account/2fa` endpoints. Everything else answers 403 with `code: two_factor_required` and a localized message; the web client then opens the Security page with a banner.
- Q: Who can change it? → A: Anyone with the staff-management permission (Owners), via `PUT /api/clinic/security`.
- Q: Patients? → A: Not affected (portal accounts are not staff).
- Q: Cost per request? → A: One extra user lookup, only for clinics that enabled the requirement.

## Requirements *(mandatory)*

- **FR-001**: A clinic MUST be able to require two-step verification of its staff, default off.
- **FR-002**: With the requirement on, staff without two-step verification MUST get 403 `two_factor_required` on every endpoint except setup and `GET /api/clinic`.
- **FR-003**: Enabling MUST be refused until the Owner has two-step verification.
- **FR-004**: The Staff page MUST offer the toggle; the client MUST send blocked users to Security with an explanation.
