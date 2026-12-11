using MedFlow.Core.Interfaces;
using MedFlow.Infrastructure.Reminders;
using Microsoft.Extensions.Options;

namespace MedFlow.Api.Services;

public class ReminderBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ReminderSettings _settings;
    private readonly ILogger<ReminderBackgroundService> _logger;
    private readonly BackgroundJobMonitor? _monitor;
    private const string JobName = "reminders";

    public ReminderBackgroundService(IServiceScopeFactory scopes, IOptions<ReminderSettings> settings,
        ILogger<ReminderBackgroundService> logger, BackgroundJobMonitor? monitor = null)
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
                await scope.ServiceProvider.GetRequiredService<IReminderProcessor>().ProcessDueAsync(stoppingToken);
                _monitor?.Success(JobName);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
            catch (Exception ex)
            {
                _monitor?.Failure(JobName);
                _logger.LogError(ex, "Reminder pass failed");
            }
        } while (await WaitAsync(timer, stoppingToken));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try { return await timer.WaitForNextTickAsync(ct); }
        catch (OperationCanceledException) { return false; }
    }
}
