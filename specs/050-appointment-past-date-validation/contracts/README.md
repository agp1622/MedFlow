# Contracts

POST/PUT `/api/appointments`: 400 `ValidationProblemDetails` with `errors.scheduledAt` when the time is more than 12h in the past.
