# Research: Schedule Overdue and Expiry Status Updaters

- **Decision**: separate hosted service rather than extending `ReminderBackgroundService`. **Why**: independent failure and cadence (reminders every 15 minutes, upkeep hourly). **Rejected**: one combined loop.
- **Decision**: load-and-save in batches of 500 instead of `ExecuteUpdateAsync`. **Why**: stamps `UpdatedAt` through `SaveChangesAsync`, works on the in-memory provider used by tests, and the candidate set is small. **Rejected**: bulk SQL update (untestable here, skips `UpdatedAt`).
- **Decision**: overdue means `DueDate < start of today (UTC)`. **Why**: due dates are entered as dates (midnight), so comparing with the current instant marked invoices overdue during their due day.
- **Decision**: expire from both Active and ExpiringSoon. **Why**: the original only expired Active rows, which would strand ExpiringSoon rows once the job runs.
- **Side effect handled**: moving rows to ExpiringSoon would have dropped them from the dashboard active count and `GetExpiringCountAsync`; both now include ExpiringSoon.
