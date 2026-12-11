# Feature Specification: Refresh Tokens and Sign-out

**Feature Branch**: `062-refresh-tokens-password-policy`
**Created**: 2026-12-11
**Status**: Implemented
**Input**: GitHub issue #69 (part 1 of 2) - "Real refresh tokens: stored hashed, rotated, revocable, logout and sign out everywhere". Login rate limiting was delivered in #80. Password policy, breached-password check and mandatory 2FA are the next parts.

## Clarifications

### Session 2026-12-11

- Q: Lifetimes? → A: Access token 15 minutes (`Jwt:ExpiryMinutes`, was 60), refresh token 7 days (`Jwt:RefreshExpiryDays`, which already existed in config but was unused). Each refresh issues a new refresh token, so an active user stays signed in.
- Q: Theft detection? → A: Tokens belong to a family (one sign-in). Presenting an already-rotated token revokes the whole family, except within 10 seconds of the rotation, which is treated as two browser tabs racing and only rejects that request.
- Q: Where does the client keep it? → A: In local storage next to the access token. That is exposed to script injection like the access token already is; moving both to httpOnly cookies would need a same-site deployment and is out of scope.
- Q: What does "sign out everywhere" do to access tokens already issued? → A: They stay valid until they expire (at most 15 minutes); only refresh is cut.
- Q: Password reset? → A: Revokes every refresh token of the user.
- Q: Refresh for deactivated users? → A: Role and clinic membership are re-read on each refresh (as on every request); a locked-out user cannot refresh.

## Requirements *(mandatory)*

- **FR-001**: Every sign-in method MUST return a random refresh token; only its SHA-256 hash is stored.
- **FR-002**: `POST /api/auth/refresh` MUST rotate the token and return a new token pair, or 401.
- **FR-003**: Reuse of a rotated token MUST end that sign-in (family), outside the 10 second grace.
- **FR-004**: `POST /api/auth/logout` MUST end one sign-in and always succeed; `POST /api/auth/logout-all` (authenticated) MUST end all of the user's sign-ins.
- **FR-005**: The client MUST renew an expired access token once and retry, signing the user out only if that fails, and MUST call logout on sign-out.
- **FR-006**: The Security page MUST offer "Sign out everywhere".
