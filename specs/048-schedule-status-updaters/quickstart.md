# Quickstart: Schedule Overdue and Expiry Status Updaters

1. `dotnet test MedFlow.sln --filter "FullyQualifiedName~StatusMaintenance"` runs the new tests.
2. Run the API; the pass logs "Status maintenance: ..." when it changes anything (at startup, then hourly).
3. Change the cadence with `Maintenance__IntervalMinutes` (1 to 1440).
