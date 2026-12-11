# Feature Specification: Stronger Password Policy

**Feature Branch**: `063-password-policy`
**Created**: 2026-12-11
**Status**: Implemented
**Input**: GitHub issue #69 (part 2) - "Stronger password policy and breached-password check". Refresh tokens shipped in #102; the clinic-wide 2FA requirement is the remaining part.

## Clarifications

### Session 2026-12-11

- Q: What rules? → A: At least 10 characters (was 8), upper case, lower case (new), a digit, at least 4 distinct characters. No special-character requirement, following current guidance that length and blocklists beat composition rules.
- Q: Beyond composition? → A: A small list of famous passwords (English and Spanish) is refused, as is any password containing the user's email name or first/last name (4+ letters, to avoid rejecting innocent fragments), and any password found in known breaches.
- Q: How is the breach check done without leaking passwords? → A: Have I Been Pwned's range API with k-anonymity: only the first 5 hex characters of the SHA-1 hash are sent, with padding. It times out after 2 seconds and a failed lookup allows the password (availability over strictness). `Security:BreachedPasswordCheck=false` turns it off; tests turn it off.
- Q: Existing users? → A: Unaffected until they set a new password (rules apply to register, reset and invitation acceptance, not to login).
- Q: Where are the rules enforced? → A: Server (source of truth, localized messages) and the client forms (register, reset, patient and staff invitation) through one shared `strongPassword` schema.

## Requirements *(mandatory)*

- **FR-001**: Registration, reset and invitation acceptance MUST reject passwords that break the rules above with localized messages.
- **FR-002**: The breach lookup MUST send only a hash prefix and MUST NOT block sign-up when the service is unreachable.
- **FR-003**: The client MUST show the same length and character rules before submitting.
