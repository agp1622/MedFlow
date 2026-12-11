# Implementation Plan

Branch `063-password-policy`, issue #69 part 2.

- Infrastructure: `PasswordPolicy`, `StrongPasswordValidator` (Identity `IPasswordValidator`), `IBreachedPasswordChecker` + `PwnedPasswordChecker`; Identity options (10 chars, lower case, 4 unique).
- Api: messages and `IdentityMessages` mapping for the three new codes.
- Client: `utils/password.ts` shared zod rule, register error shows the server message, placeholders and i18n.
- Tests: `PasswordPolicyTests` (fake breach checker), `LocalizationTests` updated to 10.
