# Research: Patient Birth Date Validation

- **Decision**: range 1900-01-01..today, same as the intake form and insurance subscriber checks. **Why**: one consistent rule. **Rejected**: the 1890 floor suggested in the issue (inconsistent with existing rules).
- **Decision**: server tolerates +1 day. **Why**: UTC server clock vs. local clinic dates. **Rejected**: strict UTC today (rejects legitimate same-day births east of UTC).
- **Decision**: do not auto-correct legacy bad dates. **Why**: never overwrite user-entered data silently; clamp the displayed age instead.
- **Decision**: put `isValidBirthDate`/`todayISO` in `utils/dates.ts` so the date-input issue (#86) can reuse them.
