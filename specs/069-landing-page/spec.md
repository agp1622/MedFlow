# Feature Specification: Public landing and pricing page

**Feature Branch**: `069-landing-page`
**Issue**: Part of #63 (public landing/pricing page leading to signup)

## User Scenarios & Testing
### User Story 1 - A visitor understands MedFlow and signs up (P1)
Someone who is not signed in opens the site address and sees a landing page (Spanish by default, English via the switcher) with what MedFlow does, a pricing section and clear "Create your account" and "Sign in" actions.

**Acceptance**
1. `/` for a signed-out visitor goes to `/welcome`; every other protected address still goes to `/login`.
2. Signed-in users never see it (they go to their home).
3. The primary action leads to `/register`; no horizontal scrolling at 375px width.

### User Story 2 - Pricing without invented numbers (P2)
Plans and prices are undecided (#62). The pricing section shows a "being finalised" note. Prices appear only when entries are added to `src/config/plans.ts`, with names and descriptions in the i18n resources.

## Requirements
FR-001 public `/welcome` route; FR-002 bare-address redirect for signed-out visitors; FR-003 es/en copy; FR-004 data-driven plan list, empty by default.

## Out of scope
Terms and privacy links (#61), real plans and checkout (#62), welcome emails (#67).
