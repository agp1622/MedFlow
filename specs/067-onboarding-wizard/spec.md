# Feature Specification: First-login onboarding wizard and sample data

**Feature Branch**: `067-onboarding-wizard`
**Issue**: Part of #63 (wizard and sample data criteria)

## User Scenarios & Testing

### User Story 1 - Set up my clinic on first login (P1)
A new Owner sees a short wizard: clinic name, address, tax id, specialty; working hours and days, language; optional logo. Every step is optional and the whole wizard can be skipped. It is not shown again once finished or skipped.

**Acceptance**
1. A newly registered clinic reports `onboardingCompleted=false`; existing clinics report true.
2. Saving the profile validates every field; invalid values are rejected with a localized message.
3. Only Owners can change the profile, logo, sample data or finish the wizard; any staff member can read the profile.

### User Story 2 - Logo (P2)
PNG, JPEG or WebP up to 256 KB. The type comes from the file bytes (not the name or declared type); SVG and anything else is refused. The logo is only readable by its own clinic.

### User Story 3 - Explore with sample data, remove in one step (P2)
The Owner may add 4 demo patients with future appointments. Adding twice is a no-op. One action removes them and their records; real data and other clinics are untouched. The Staff page shows a removal card (with a confirm step) while sample data exists.

### Edge Cases
- Sample records are soft-deleted like any app deletion, so nothing dangles.
- Tax id allows letters, digits, space, dot, hyphen, slash (max 30). Hours need both times, HH:mm, opening before closing.
- Choosing a language in the wizard also switches the UI language.

## Requirements
FR-001 profile GET/PUT; FR-002 onboarding complete; FR-003 logo PUT/GET/DELETE with magic-byte check; FR-004 sample data POST/DELETE; FR-005 wizard UI for Owners only; FR-006 migration marks existing clinics complete.

## Out of scope (rest of #63)
Public landing/pricing page; welcome email sequence (needs the email provider, #67).
