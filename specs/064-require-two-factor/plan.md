# Implementation Plan

Branch `064-require-two-factor`, issue #69 part 3.

- Core: `Clinic.RequireTwoFactor`, `ClinicScope.RequireTwoFactor`, `ClinicDto.RequireTwoFactor`; migration `AddClinicRequireTwoFactor`.
- Api: `[AllowWithoutTwoFactor]`, check in `PermissionAuthorizationHandler`, `TwoFactorRequiredResultHandler` (403 with code), `PUT /api/clinic/security`.
- Client: toggle on Staff page, 403 handling in `api/client.ts`, banner on Security.
- Tests: `ClinicRequireTwoFactorTests`.
