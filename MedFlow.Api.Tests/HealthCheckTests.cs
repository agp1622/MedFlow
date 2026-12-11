using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MedFlow.Api.Services;
using MedFlow.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MedFlow.Api.Tests;

/// <summary>Issue #66: liveness and readiness endpoints, background job monitoring.</summary>
public class HealthCheckTests : IClassFixture<TestApiFactory>
{
    private readonly TestApiFactory _f;
    public HealthCheckTests(TestApiFactory f) => _f = f;

    [Fact]
    public async Task Liveness_is_public_and_reports_healthy()
    {
        var res = await _f.CreateClient().GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("Healthy", (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Readiness_lists_database_and_background_jobs_without_details()
    {
        var res = await _f.CreateClient().GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();
        var names = json.GetProperty("checks").EnumerateArray().Select(c => c.GetProperty("name").GetString()).ToList();
        Assert.Contains("database", names);
        Assert.Contains("background-jobs", names);
        Assert.DoesNotContain("description", await res.Content.ReadAsStringAsync());
        Assert.Contains("no-store", res.Headers.CacheControl!.ToString());
    }

    [Fact]
    public async Task A_failing_job_makes_readiness_degraded_but_still_200_and_recovers()
    {
        var monitor = _f.Services.GetRequiredService<BackgroundJobMonitor>();
        monitor.Register("test-job", TimeSpan.FromMinutes(5));
        monitor.Failure("test-job");
        try
        {
            var res = await _f.CreateClient().GetAsync("/health/ready");
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            Assert.Equal("Degraded", (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());

            monitor.Success("test-job");
            var ok = await _f.CreateClient().GetAsync("/health/ready");
            Assert.Equal("Healthy", (await ok.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
        }
        finally { monitor.Success("test-job"); }
    }

    [Fact]
    public void A_job_that_has_not_finished_for_three_intervals_is_unhealthy()
    {
        var m = new BackgroundJobMonitor();
        m.Register("reminders", TimeSpan.FromMinutes(15));
        Assert.Empty(m.Unhealthy(DateTime.UtcNow));
        Assert.Contains("reminders", m.Unhealthy(DateTime.UtcNow.AddMinutes(15 * 3 + 2)));
        m.Success("reminders");
        Assert.Empty(m.Unhealthy(DateTime.UtcNow.AddMinutes(30)));
    }

    [Fact]
    public async Task Database_check_is_unhealthy_when_the_database_cannot_be_reached_and_hides_the_reason()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=127.0.0.1,1;Database=x;User Id=sa;Password=x;Connect Timeout=1;TrustServerCertificate=True").Options;
        await using var db = new AppDbContext(options);
        var result = await new DatabaseHealthCheck(db).CheckHealthAsync(new HealthCheckContext());
        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Null(result.Exception);
    }
}
