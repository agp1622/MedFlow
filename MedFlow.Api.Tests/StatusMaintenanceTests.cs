using System.Net.Http.Json;
using System.Text.Json;
using MedFlow.Core.Entities;
using MedFlow.Core.Enums;
using MedFlow.Core.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedFlow.Api.Tests;

public class StatusMaintenanceTests : IClassFixture<TestApiFactory>
{
    private readonly TestApiFactory _f;
    public StatusMaintenanceTests(TestApiFactory f) => _f = f;

    private static DateOnly Day(int offset) => DateOnly.FromDateTime(DateTime.UtcNow.AddDays(offset));

    private async Task<StatusMaintenanceResult> RunAsync()
    {
        using var scope = _f.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IStatusMaintenance>().RunAsync();
    }

    private async Task<(AuthResult Doctor, int PatientId)> SetupAsync(string tag)
    {
        var doctor = await _f.RegisterDoctorAsync($"doc-{tag}@x.com");
        return (doctor, await _f.CreatePatientAsync(doctor.Token, $"p-{tag}@x.com", tag));
    }

    private Task<int> AddInvoiceAsync(AuthResult d, int pid, string number, InvoiceStatus status, DateTime? due, bool deleted = false) =>
        _f.WithDbAsync(async db =>
        {
            var inv = new Invoice { PatientId = pid, DoctorId = d.UserId, InvoiceNumber = number, ServiceDescription = "S",
                Amount = 10m, Status = status, DueDate = due, IsDeleted = deleted };
            db.Invoices.Add(inv);
            await db.SaveChangesAsync();
            return inv.Id;
        });

    private Task<int> AddRxAsync(AuthResult d, int pid, PrescriptionStatus status, int expiresInDays) =>
        _f.WithDbAsync(async db =>
        {
            var rx = new Prescription { PatientId = pid, DoctorId = d.UserId, DrugName = "D", Dosage = "1", Frequency = "daily",
                IssuedDate = Day(-100), ExpiryDate = Day(expiresInDays), Status = status };
            db.Prescriptions.Add(rx);
            await db.SaveChangesAsync();
            return rx.Id;
        });

    private Task<InvoiceStatus> InvoiceStatusAsync(int id) =>
        _f.WithDbAsync(async db => (await db.Invoices.IgnoreQueryFilters().AsNoTracking().FirstAsync(i => i.Id == id)).Status);

    private Task<PrescriptionStatus> RxStatusAsync(int id) =>
        _f.WithDbAsync(async db => (await db.Prescriptions.AsNoTracking().FirstAsync(r => r.Id == id)).Status);

    [Fact]
    public async Task Pending_invoices_past_their_due_date_become_overdue_and_others_are_left_alone()
    {
        var (d, pid) = await SetupAsync("inv");
        var yesterday = DateTime.UtcNow.Date.AddDays(-1);
        var pastDue = await AddInvoiceAsync(d, pid, "INV-M1", InvoiceStatus.Pending, yesterday);
        var dueToday = await AddInvoiceAsync(d, pid, "INV-M2", InvoiceStatus.Pending, DateTime.UtcNow.Date);
        var future = await AddInvoiceAsync(d, pid, "INV-M3", InvoiceStatus.Pending, DateTime.UtcNow.Date.AddDays(5));
        var noDue = await AddInvoiceAsync(d, pid, "INV-M4", InvoiceStatus.Pending, null);
        var paid = await AddInvoiceAsync(d, pid, "INV-M5", InvoiceStatus.Paid, yesterday);
        var cancelled = await AddInvoiceAsync(d, pid, "INV-M6", InvoiceStatus.Cancelled, yesterday);
        var draft = await AddInvoiceAsync(d, pid, "INV-M7", InvoiceStatus.Draft, yesterday);
        var deleted = await AddInvoiceAsync(d, pid, "INV-M8", InvoiceStatus.Pending, yesterday, deleted: true);

        var result = await RunAsync();

        Assert.True(result.InvoicesMarkedOverdue >= 1);
        Assert.Equal(InvoiceStatus.Overdue, await InvoiceStatusAsync(pastDue));
        Assert.Equal(InvoiceStatus.Pending, await InvoiceStatusAsync(dueToday));
        Assert.Equal(InvoiceStatus.Pending, await InvoiceStatusAsync(future));
        Assert.Equal(InvoiceStatus.Pending, await InvoiceStatusAsync(noDue));
        Assert.Equal(InvoiceStatus.Paid, await InvoiceStatusAsync(paid));
        Assert.Equal(InvoiceStatus.Cancelled, await InvoiceStatusAsync(cancelled));
        Assert.Equal(InvoiceStatus.Draft, await InvoiceStatusAsync(draft));
        Assert.Equal(InvoiceStatus.Pending, await InvoiceStatusAsync(deleted));
    }

    [Fact]
    public async Task Prescriptions_expire_or_become_expiring_soon_by_date()
    {
        var (d, pid) = await SetupAsync("rx");
        var lapsed = await AddRxAsync(d, pid, PrescriptionStatus.Active, -1);
        var soonLapsed = await AddRxAsync(d, pid, PrescriptionStatus.ExpiringSoon, -1);
        var soon = await AddRxAsync(d, pid, PrescriptionStatus.Active, 10);
        var today = await AddRxAsync(d, pid, PrescriptionStatus.Active, 0);
        var far = await AddRxAsync(d, pid, PrescriptionStatus.Active, 60);
        var cancelled = await AddRxAsync(d, pid, PrescriptionStatus.Cancelled, -5);

        await RunAsync();

        Assert.Equal(PrescriptionStatus.Expired, await RxStatusAsync(lapsed));
        Assert.Equal(PrescriptionStatus.Expired, await RxStatusAsync(soonLapsed));
        Assert.Equal(PrescriptionStatus.ExpiringSoon, await RxStatusAsync(soon));
        Assert.Equal(PrescriptionStatus.ExpiringSoon, await RxStatusAsync(today));
        Assert.Equal(PrescriptionStatus.Active, await RxStatusAsync(far));
        Assert.Equal(PrescriptionStatus.Cancelled, await RxStatusAsync(cancelled));
    }

    [Fact]
    public async Task A_second_run_changes_nothing()
    {
        var (d, pid) = await SetupAsync("idem");
        await AddInvoiceAsync(d, pid, "INV-I1", InvoiceStatus.Pending, DateTime.UtcNow.Date.AddDays(-3));
        await AddRxAsync(d, pid, PrescriptionStatus.Active, -2);
        await RunAsync();

        var again = await RunAsync();
        Assert.Equal(new StatusMaintenanceResult(0, 0), again);
    }

    [Fact]
    public async Task Dashboard_reflects_overdue_invoices_and_expiring_prescriptions_after_a_run()
    {
        var (d, pid) = await SetupAsync("dash");
        await AddInvoiceAsync(d, pid, "INV-D1", InvoiceStatus.Pending, DateTime.UtcNow.Date.AddDays(-2));
        await AddRxAsync(d, pid, PrescriptionStatus.Active, 5);
        await AddRxAsync(d, pid, PrescriptionStatus.Active, 90);

        var before = await _f.ClientFor(d.Token).GetFromJsonAsync<JsonElement>("/api/dashboard");
        Assert.Equal(0, before.GetProperty("overdueInvoices").GetInt32());
        Assert.Equal(2, before.GetProperty("activePrescriptions").GetInt32());

        await RunAsync();

        var after = await _f.ClientFor(d.Token).GetFromJsonAsync<JsonElement>("/api/dashboard");
        Assert.Equal(1, after.GetProperty("overdueInvoices").GetInt32());
        Assert.Equal(1, after.GetProperty("expiringPrescriptions").GetInt32());
        // An expiring prescription is still an active one
        Assert.Equal(2, after.GetProperty("activePrescriptions").GetInt32());
    }

    private class CountingMaintenance : IStatusMaintenance
    {
        public int Runs;
        public Task<StatusMaintenanceResult> RunAsync(CancellationToken ct = default)
        {
            Interlocked.Increment(ref Runs);
            return Task.FromResult(new StatusMaintenanceResult(0, 0));
        }
    }

    [Fact]
    public async Task The_background_service_runs_a_pass_at_startup_and_survives_failures()
    {
        var counting = new CountingMaintenance();
        var services = new ServiceCollection().AddSingleton<IStatusMaintenance>(counting).BuildServiceProvider();
        var service = new MedFlow.Api.Services.StatusMaintenanceBackgroundService(
            services.GetRequiredService<IServiceScopeFactory>(),
            Microsoft.Extensions.Options.Options.Create(new MedFlow.Infrastructure.Maintenance.MaintenanceSettings()),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<MedFlow.Api.Services.StatusMaintenanceBackgroundService>.Instance);

        await service.StartAsync(CancellationToken.None);
        for (var i = 0; i < 50 && counting.Runs == 0; i++) await Task.Delay(100);
        await service.StopAsync(CancellationToken.None);

        Assert.Equal(1, counting.Runs);
    }

    [Fact]
    public async Task The_background_service_keeps_running_when_a_pass_throws()
    {
        var services = new ServiceCollection().BuildServiceProvider(); // IStatusMaintenance missing: the pass throws
        var service = new MedFlow.Api.Services.StatusMaintenanceBackgroundService(
            services.GetRequiredService<IServiceScopeFactory>(),
            Microsoft.Extensions.Options.Options.Create(new MedFlow.Infrastructure.Maintenance.MaintenanceSettings()),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<MedFlow.Api.Services.StatusMaintenanceBackgroundService>.Instance);

        await service.StartAsync(CancellationToken.None);
        await Task.Delay(300);
        Assert.False(service.ExecuteTask!.IsFaulted);
        await service.StopAsync(CancellationToken.None);
    }

    [Theory]
    [InlineData(0, 60)]
    [InlineData(-5, 60)]
    [InlineData(1441, 60)]
    [InlineData(15, 15)]
    public void Interval_outside_1_to_1440_minutes_falls_back_to_default(int configured, int expected) =>
        Assert.Equal(expected, new MedFlow.Infrastructure.Maintenance.MaintenanceSettings { IntervalMinutes = configured }.EffectiveIntervalMinutes);
}
