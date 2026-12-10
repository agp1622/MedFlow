# Tasks: Schedule Overdue and Expiry Status Updaters

## Phase 1: Foundational

- [x] T001 Add `IStatusMaintenance` and `StatusMaintenanceResult`; make the two updaters return `Task<int>` in MedFlow.Core/Interfaces/IRepositories.cs
- [x] T002 Rewrite `UpdateOverdueStatusesAsync` / `UpdateExpiryStatusesAsync` in MedFlow.Infrastructure/Repositories/Repositories.cs (batched, ExpiringSoon can expire, overdue from tomorrow)
- [x] T003 [P] Include ExpiringSoon in `GetExpiringCountAsync` and the dashboard active-prescription count

## Phase 2: User Stories 1-3

- [x] T004 [US1] [US2] Add MedFlow.Infrastructure/Maintenance/MaintenanceSettings.cs and StatusMaintenanceProcessor.cs; register in DependencyInjection.cs
- [x] T005 [US3] Add MedFlow.Api/Services/StatusMaintenanceBackgroundService.cs; register in Program.cs; add `Maintenance` to appsettings.json
- [x] T006 Add MedFlow.Api.Tests/StatusMaintenanceTests.cs (transitions, boundaries, idempotence, dashboard, service loop, settings)

## Phase 3: Polish

- [x] T007 Document `Maintenance:IntervalMinutes` in README.md
- [x] T008 Run dotnet build and dotnet test
