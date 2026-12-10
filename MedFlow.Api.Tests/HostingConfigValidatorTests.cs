using MedFlow.Api.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace MedFlow.Api.Tests;

/// <summary>Issue #82: no wildcard hosts, placeholders or unsafe CORS origins outside Development.</summary>
public class HostingConfigValidatorTests
{
    private sealed class FakeEnv(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "MedFlow.Api";
        public string ContentRootPath { get; set; } = "/";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static readonly string[] GoodOrigins = ["https://app.medflow.es"];
    private static void Run(string[]? origins, string? hosts, string env = "Production") =>
        HostingConfigValidator.Validate(origins, hosts, new FakeEnv(env));

    [Fact]
    public void Production_accepts_exact_hosts_and_https_origins() =>
        Run(["https://app.medflow.es", "http://localhost:5173"], "api.medflow.es;api2.medflow.es");

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    public void Development_and_testing_are_not_checked(string env) => Run(null, "*", env);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("*")]
    [InlineData("api.medflow.es;*")]
    [InlineData("*:443")]
    [InlineData("YOUR_API_HOST")]
    public void Production_rejects_missing_wildcard_or_placeholder_hosts(string? hosts) =>
        Assert.Throws<InvalidOperationException>(() => Run(GoodOrigins, hosts));

    [Theory]
    [InlineData("https://YOUR_AZURE_STATIC_WEB_APP_URL")]
    [InlineData("https://*.medflow.es")]
    [InlineData("*")]
    [InlineData("app.medflow.es")]
    [InlineData("https://app.medflow.es/path")]
    [InlineData("http://app.medflow.es")]
    public void Production_rejects_unsafe_origins(string origin) =>
        Assert.Throws<InvalidOperationException>(() => Run([origin], "api.medflow.es"));

    [Fact]
    public void Production_rejects_no_origins()
    {
        Assert.Throws<InvalidOperationException>(() => Run(null, "api.medflow.es"));
        Assert.Throws<InvalidOperationException>(() => Run([], "api.medflow.es"));
    }

    [Fact]
    public void Messages_do_not_echo_the_configured_values()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Run(["https://YOUR_SECRET_HOST"], "api.medflow.es"));
        Assert.DoesNotContain("YOUR_SECRET_HOST", ex.Message);
    }
}
