# Implementation Plan

Branch `055-login-rate-limiting`, issue #80.

- API: `auth-login` policy in `Program.cs` (limit read per request from configuration), `[EnableRateLimiting]` on three AuthController actions, README config row.
- Client: 429 message in login, register and Google handlers.
- Tests: `AuthRateLimitTests` with a factory that sets the limit to 3; `TestApiFactory` raises the default to 1000 so other tests are unaffected.
