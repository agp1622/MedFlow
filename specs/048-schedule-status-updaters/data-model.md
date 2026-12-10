# Data Model: Schedule Overdue and Expiry Status Updaters

No schema change and no migration. State transitions applied by the job:

| Entity | From | To | When |
|--------|------|----|------|
| Invoice | Pending | Overdue | DueDate before today (UTC); null DueDate never |
| Prescription | Active, ExpiringSoon | Expired | ExpiryDate before today |
| Prescription | Active | ExpiringSoon | ExpiryDate from today to today + 30 days |

Soft-deleted rows are excluded by the existing query filters. Setting: `Maintenance:IntervalMinutes` (default 60).
