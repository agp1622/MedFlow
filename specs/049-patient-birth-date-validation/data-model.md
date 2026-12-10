# Data Model: Patient Birth Date Validation

No schema change and no migration. Rule applied to `Patient.DateOfBirth` on create and update: `1900-01-01 <= value <= today (UTC) + 1 day`.
`Patient.Age` is clamped to a minimum of 0.
