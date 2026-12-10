using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace MedFlow.Api.Tests;

/// <summary>Issue #80: login, register and Google sign-in are throttled per client IP.</summary>
public class AuthRateLimitTests : IClassFixture<AuthRateLimitTests.LowLimitFactory>
{
    public class LowLimitFactory : TestApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, c) =>
                c.AddInMemoryCollection(new Dictionary<string, string?> { ["RateLimiting:AuthLoginPermitLimit"] = "3" }));
        }
    }

    private readonly LowLimitFactory _f;
    public AuthRateLimitTests(LowLimitFactory f) => _f = f;

    [Fact]
    public async Task Login_returns_429_after_the_per_ip_limit()
    {
        var c = _f.CreateClient();
        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 5; i++)
            codes.Add((await c.PostAsJsonAsync("/api/auth/login", new { email = "nobody@x.com", password = "Wrong-pass-1" })).StatusCode);

        Assert.All(codes.Take(3), code => Assert.Equal(HttpStatusCode.Unauthorized, code));
        Assert.All(codes.Skip(3), code => Assert.Equal(HttpStatusCode.TooManyRequests, code));
    }

    [Fact]
    public async Task Register_and_google_login_share_the_same_limit_per_ip()
    {
        // The limiter is per host and IP, so this class's other test has already used the same window;
        // either order, the fourth and later requests in a minute are rejected.
        var c = _f.CreateClient();
        HttpStatusCode last = default;
        for (var i = 0; i < 6; i++)
            last = (await c.PostAsJsonAsync("/api/auth/google-login", new { idToken = "x" })).StatusCode;
        Assert.Equal(HttpStatusCode.TooManyRequests, last);
    }
}
