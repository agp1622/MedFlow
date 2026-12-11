using System.Collections.Concurrent;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MedFlow.Api.Services;

/// <summary>
/// Remembers when each background job (reminders, status maintenance) last finished a pass and whether it failed, so
/// the readiness endpoint can report a stuck or failing job. Holds no patient data.
/// </summary>
public sealed class BackgroundJobMonitor
{
    private sealed record State(TimeSpan Interval, DateTime StartedAt, DateTime? LastSuccess, bool LastFailed);
    private readonly ConcurrentDictionary<string, State> _jobs = new();

    public void Register(string job, TimeSpan interval) =>
        _jobs.AddOrUpdate(job, new State(interval, DateTime.UtcNow, null, false), (_, s) => s with { Interval = interval });

    public void Success(string job) =>
        _jobs.AddOrUpdate(job, new State(TimeSpan.FromMinutes(60), DateTime.UtcNow, DateTime.UtcNow, false), (_, s) => s with { LastSuccess = DateTime.UtcNow, LastFailed = false });

    public void Failure(string job) =>
        _jobs.AddOrUpdate(job, new State(TimeSpan.FromMinutes(60), DateTime.UtcNow, null, true), (_, s) => s with { LastFailed = true });

    /// <summary>Jobs that failed on their last pass, or have not finished one for three intervals.</summary>
    public IReadOnlyList<string> Unhealthy(DateTime now) =>
        _jobs.Where(kv =>
        {
            var s = kv.Value;
            if (s.LastFailed) return true;
            var reference = s.LastSuccess ?? s.StartedAt;
            return now - reference > s.Interval * 3 + TimeSpan.FromMinutes(1);
        }).Select(kv => kv.Key).OrderBy(k => k).ToList();
}

public sealed class BackgroundJobsHealthCheck : IHealthCheck
{
    private readonly BackgroundJobMonitor _monitor;
    public BackgroundJobsHealthCheck(BackgroundJobMonitor monitor) => _monitor = monitor;

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var bad = _monitor.Unhealthy(DateTime.UtcNow);
        // Degraded, not Unhealthy: restarting the instance would not fix a failing job and the site itself still works
        return Task.FromResult(bad.Count == 0
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded("Background job failing or stalled: " + string.Join(", ", bad)));
    }
}

public sealed class DatabaseHealthCheck : IHealthCheck
{
    private readonly MedFlow.Infrastructure.Data.AppDbContext _db;
    public DatabaseHealthCheck(MedFlow.Infrastructure.Data.AppDbContext db) => _db = db;

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            return await _db.Database.CanConnectAsync(timeout.Token) ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("Database unreachable");
        }
        catch (Exception)
        {
            return HealthCheckResult.Unhealthy("Database unreachable");
        }
    }
}

public static class HealthResponse
{
    public static Task WriteAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json";
        context.Response.Headers.CacheControl = "no-store";
        return context.Response.WriteAsJsonAsync(new
        {
            status = report.Status.ToString(),
            checks = report.Entries.Select(e => new { name = e.Key, status = e.Value.Status.ToString() })
        });
    }
}
