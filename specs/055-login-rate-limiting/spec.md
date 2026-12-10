# Feature Specification: Login Rate Limiting

**Feature Branch**: `055-login-rate-limiting`
**Created**: 2026-12-10
**Status**: Implemented
**Input**: GitHub issue #80 - "[MEDIUM] Weak Fallback Rate Limiting Policy for Login & Authentication"

## Clarifications

### Session 2026-12-10

- Q: Limit? → A: 10 requests per minute per client IP, as the issue suggests, configurable with `RateLimiting:AuthLoginPermitLimit`.
- Q: Which endpoints? → A: login, register and Google sign-in share one limiter policy (`auth-login`). Forgot-password, two-factor and invitation endpoints already have their own.
- Q: Behind a proxy? → A: The limiter keys on the connection's remote IP. When the API sits behind a reverse proxy the forwarded-headers middleware must be configured, which belongs to production hosting (issue #65); until then all traffic would share one IP.
- Q: The rest of #69 (refresh tokens, password policy)? → A: Out of scope here; #69 stays open.

## Requirements *(mandatory)*

- **FR-001**: `POST /api/auth/login`, `/register` and `/google-login` MUST return 429 beyond the per-IP limit.
- **FR-002**: The limit MUST be configurable and default to 10 per minute.
- **FR-003**: The login, register and Google forms MUST say "too many requests" on a 429 instead of "invalid credentials".
