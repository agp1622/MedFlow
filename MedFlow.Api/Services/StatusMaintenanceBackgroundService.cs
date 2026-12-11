using MedFlow.Core.Interfaces;
using MedFlow.Infrastructure.Maintenance;
using Microsoft.Extensions.Options;

namespace MedFlow.Api.Services;

/// <summary>Runs the time-based status changes (overdue invoices, expiring prescriptions) at startup and then on an interval.</summary>
public class StatusMaintenanceBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly MaintenanceSettings _settings;
    private readonly ILogger<StatusMaintenanceBackgroundService> _logger;
    private readonly BackgroundJobMonitor? _monitor;
    private const string JobName = "status-maintenance";

    public StatusMaintenanceBackgroundService(IServiceScopeFactory scopes, IOptions<MaintenanceSettings> settings,
        ILogger<StatusMaintenanceBackgroundService> logger, BackgroundJobMonitor? monitor = null)
    {
        _scopes = scopes; _settings = settings.Value; _logger = logger; _monitor = monitor;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _monitor?.Register(JobName, TimeSpan.FromMinutes(_settings.EffectiveIntervalMinutes));
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(_settings.EffectiveIntervalMinutes));
        do
        {
            try
            {
                using var scope = _scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IStatusMaintenance>().RunAsync(stoppingToken);
                _monitor?.Success(JobName);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
            catch (Exception ex)
            {
                _monitor?.Failure(JobName);
                _logger.LogError(ex, "Status maintenance pass failed");
            }
        } while (await WaitAsync(timer, stoppingToken));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try { return await timer.WaitForNextTickAsync(ct); }
        catch (OperationCanceledException) { return false; }
    }
}
