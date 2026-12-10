# Implementation Plan: Schedule Overdue and Expiry Status Updaters

**Branch**: `048-schedule-status-updaters` | **Date**: 2026-12-10 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `/specs/048-schedule-status-updaters/spec.md` (GitHub #83)

## Summary

Add a hosted service that calls a small `IStatusMaintenance` processor, which runs the existing
`UpdateOverdueStatusesAsync` and `UpdateExpiryStatusesAsync` repository methods. Fix those methods (ExpiringSoon can
expire; same-day invoices are not overdue; batched tracked updates so `UpdatedAt` is stamped and tests run on the
in-memory provider) and make them return the number of rows changed.

## Technical Context

**Language/Version**: C# / .NET 8
**Primary Dependencies**: ASP.NET Core hosted services, EF Core
**Storage**: existing tables only (no schema change, no migration)
**Testing**: xUnit with TestApiFactory (in-memory EF)
**Constraints**: runs across all clinics; hosted services are removed by the test factory, so the service is unit-tested directly

## Constitution Check

- I Git workflow: PR into `dev`, "Closes #83". Pass.
- II Layering: interface in Core, processor in Infrastructure, hosted service in Api. Pass.
- III API contracts: none changed. Pass.
- V Simplicity: mirrors the existing reminder service; one setting. Pass.

## Project Structure

```text
specs/048-schedule-status-updaters/
MedFlow.Core/Interfaces/IRepositories.cs                (IStatusMaintenance, int-returning updaters)
MedFlow.Infrastructure/Maintenance/                     (MaintenanceSettings, StatusMaintenanceProcessor)
MedFlow.Infrastructure/Repositories/Repositories.cs     (fixed updaters; dashboard/expiring counts include ExpiringSoon)
MedFlow.Api/Services/StatusMaintenanceBackgroundService.cs
MedFlow.Api/Program.cs, appsettings.json, MedFlow.Infrastructure/DependencyInjection.cs
MedFlow.Api.Tests/StatusMaintenanceTests.cs
```
