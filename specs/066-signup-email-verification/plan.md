# Plan
- `AuthController`: `Register` branches on `Security:RequireEmailVerification` (default true); new `verify-email` and `resend-verification`; login gate; Google login confirms the address.
- Identity email-confirmation tokens (24h default), link `{origin}/verify-email?token=&email=`.
- Migration `GrandfatherEmailConfirmation` sets EmailConfirmed=1 for existing users.
- Messages catalog gets es/en strings for the email and errors.
- Client: `CheckEmailStep`, `VerifyEmailPage`, register/login handling, i18n.
- Tests: `EmailVerificationTests` (factory with verification on); the shared factory turns it off.
