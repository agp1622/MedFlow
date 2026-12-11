# Implementation Plan

Branch `062-refresh-tokens-password-policy`, issue #69 part 1.

- Core: `RefreshToken` entity; Infrastructure: DbSet, indexes, migration `AddRefreshTokens`.
- Api: `RefreshTokenService`; `AuthController` refresh/logout/logout-all, reset-password revokes all; `Jwt:ExpiryMinutes` 15.
- Client: single-flight refresh and retry in `api/client.ts`, refresh token in the auth store, logout call, Security page button, i18n.
- Tests: `RefreshTokenTests`. Browser check with a mocked API: one refresh, request retried.
