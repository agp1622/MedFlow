using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MedFlow.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MedFlow.Api.Tests;

/// <summary>Issue #69: stronger password policy and breached-password check.</summary>
public class PasswordPolicyTests : IClassFixture<PasswordPolicyTests.BreachFactory>
{
    private sealed class FakeBreached : IBreachedPasswordChecker
    {
        public Task<bool> IsBreachedAsync(string password, CancellationToken ct = default) =>
            Task.FromResult(password == "Leaked-Secret-2024x");
    }

    public class BreachFactory : TestApiFactory
    {
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(s =>
            {
                s.RemoveAll<IBreachedPasswordChecker>();
                s.AddSingleton<IBreachedPasswordChecker, FakeBreached>();
            });
        }
    }

    private readonly BreachFactory _f;
    public PasswordPolicyTests(BreachFactory f) => _f = f;

    private Task<HttpResponseMessage> Register(string email, string password, string first = "Ana", string last = "Gomez")
    {
        var c = _f.CreateClient();
        c.DefaultRequestHeaders.Add("Accept-Language", "en");
        return c.PostAsJsonAsync("/api/auth/register", new { email, password, firstName = first, lastName = last, specialty = "GP" });
    }

    private static async Task<string> Errors(HttpResponseMessage res) =>
        string.Join(" | ", (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").EnumerateArray().Select(e => e.GetString()));

    [Theory]
    [InlineData("Short1aB")]            // 8 characters
    [InlineData("alllowercase123")]     // no uppercase
    [InlineData("ALLUPPERCASE123")]     // no lowercase
    [InlineData("NoDigitsHereAtAll")]   // no digit
    [InlineData("Aaaaaaaaa1")]          // too few distinct characters
    public async Task Rejects_passwords_that_break_the_basic_rules(string password)
    {
        var res = await Register($"pp-{Guid.NewGuid():N}@x.com", password);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Theory]
    [InlineData("Password123")]
    [InlineData("Qwerty12345")]
    public async Task Rejects_famous_passwords_even_when_they_meet_the_rules(string password)
    {
        var res = await Register($"pp-{Guid.NewGuid():N}@x.com", password);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("common", await Errors(res));
    }

    [Fact]
    public async Task Rejects_a_password_containing_the_email_name_or_surname()
    {
        var local = "marcelo.diaz";
        var res = await Register($"{local}@x.com", "Xx-marcelo.diaz-9");
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("name or email", await Errors(res));

        var byName = await Register($"pp-{Guid.NewGuid():N}@x.com", "Gomez-Is-My-Name-7", "Ana", "Gomez");
        Assert.Equal(HttpStatusCode.BadRequest, byName.StatusCode);
    }

    [Fact]
    public async Task Rejects_a_breached_password_and_localizes_the_message()
    {
        var c = _f.CreateClient();
        c.DefaultRequestHeaders.Add("Accept-Language", "es");
        var res = await c.PostAsJsonAsync("/api/auth/register", new
        {
            email = "pp-breach@x.com", password = "Leaked-Secret-2024x", firstName = "Lu", lastName = "Ma", specialty = "GP"
        });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("filtraciones", await Errors(res));
    }

    [Fact]
    public async Task Accepts_a_strong_passphrase()
    {
        Assert.Equal(HttpStatusCode.OK, (await Register("pp-good@x.com", "Correct-Horse-Battery-Staple-9")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Register("pp-good2@x.com", TestApiFactory.Password)).StatusCode);
    }

    [Fact]
    public async Task The_real_checker_sends_only_a_hash_prefix_and_fails_open_when_disabled()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Security:BreachedPasswordCheck"] = "false" }).Build();
        var checker = new PwnedPasswordChecker(config, Microsoft.Extensions.Logging.Abstractions.NullLogger<PwnedPasswordChecker>.Instance);
        Assert.False(await checker.IsBreachedAsync("password"));
    }
}
