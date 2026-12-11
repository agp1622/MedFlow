# Feature Specification: Signup email verification

**Feature Branch**: `066-signup-email-verification`
**Issue**: Part of #63 (first acceptance criterion only)

## User Scenarios & Testing

### User Story 1 - Confirm my email before using the account (P1)
A doctor registers and gets an email with a link. Until they follow it, they cannot sign in. Following it activates the account and signs them in.

**Acceptance**
1. Registering sends a verification email (Spanish or English per request language) and returns no session.
2. Signing in with the right password before confirming is refused with code `email_not_verified`.
3. A wrong password never reveals that the account exists or is unverified.
4. The link confirms the address and returns a session; replaying it fails.

### User Story 2 - Get a new link (P2)
`resend-verification` sends a fresh link and answers identically for known and unknown addresses.

### Edge Cases
- Accounts that existed before this change are marked confirmed by a migration.
- Google sign-in, staff invitations and patient portal invitations already prove the address and are confirmed.
- A user with 2FA still gets the 2FA challenge after the link.
- `Security:RequireEmailVerification=false` restores the old instant sign-up (used by the test suite and local setups).

## Requirements
- FR-001 Register creates an unconfirmed user and mails a link when verification is required.
- FR-002 Login refuses unconfirmed users after a correct password with 403 `email_not_verified`.
- FR-003 `POST /api/auth/verify-email` confirms and signs in; invalid, foreign, tampered or replayed tokens give one generic error.
- FR-004 `POST /api/auth/resend-verification` is rate limited and non-enumerating.
- FR-005 Client shows a "check your email" step with resend, and a `/verify-email` landing page.

## Out of scope (rest of #63)
Onboarding wizard, sample data, landing page, welcome email sequence.
