# Contracts
- `POST /api/auth/register` -> 200 `{verificationRequired:true,email,message}` (or the usual session when verification is off)
- `POST /api/auth/login` -> 403 `{code:"email_not_verified",error}` for an unconfirmed account with the right password
- `POST /api/auth/verify-email {email,token}` -> session, or 2FA challenge; 400 `{error}` otherwise
- `POST /api/auth/resend-verification {email}` -> 200 `{message}` always (400 for a malformed address)
