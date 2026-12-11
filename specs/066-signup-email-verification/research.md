# Research
- Decision: reuse ASP.NET Identity email-confirmation tokens rather than a custom table. Rationale: single-use via security stamp, expiry built in. Alternative: own token table (more code, no benefit).
- Decision: replay of an already-used link returns the generic invalid error so a leaked link cannot mint a second session.
- Decision: only a correct password reveals "unverified" (avoids account enumeration).
