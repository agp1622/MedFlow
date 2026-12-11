# Contracts

PUT `/api/clinic/security` `{requireTwoFactor}` returns ClinicDto (now with `requireTwoFactor`). Blocked requests: 403 `{code: "two_factor_required", error}`.
