using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;

namespace MedFlow.Api.Tests;

/// <summary>Issue #63: an account cannot be used until its email address is confirmed.</summary>
public class EmailVerificationTests : IClassFixture<EmailVerificationTests.VerifyFactory>
{
    public class VerifyFactory : TestApiFactory
    {
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, c) =>
                c.AddInMemoryCollection(new Dictionary<string, string?> { ["Security:RequireEmailVerification"] = "true" }));
        }
    }

    private readonly VerifyFactory _f;
    public EmailVerificationTests(VerifyFactory f) => _f = f;

    private HttpClient Client(string lang = "en")
    {
        var c = _f.CreateClient();
        c.DefaultRequestHeaders.Add("Accept-Language", lang);
        return c;
    }

    private async Task<HttpResponseMessage> RegisterAsync(string email, string lang = "en") =>
        await Client(lang).PostAsJsonAsync("/api/auth/register",
            new { email, password = TestApiFactory.Password, firstName = "Ana", lastName = "Gomez", specialty = "GP" });

    private (string Token, string Email) LinkFrom(string to)
    {
        var mail = _f.Email.Sent.Last(m => m.To == to);
        var token = System.Net.WebUtility.UrlDecode(Regex.Match(mail.Body, @"token=([^&""]+)").Groups[1].Value);
        return (token, to);
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    [Fact]
    public async Task Register_sends_a_link_and_returns_no_session()
    {
        var res = await RegisterAsync("ev-reg@x.com");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var j = await Json(res);
        Assert.True(j.GetProperty("verificationRequired").GetBoolean());
        Assert.False(j.TryGetProperty("token", out _));
        Assert.Contains(_f.Email.Sent, m => m.To == "ev-reg@x.com" && m.Body.Contains("/verify-email?token="));
    }

    [Fact]
    public async Task Login_is_refused_until_the_email_is_confirmed()
    {
        await RegisterAsync("ev-login@x.com");
        var res = await Client().PostAsJsonAsync("/api/auth/login", new { email = "ev-login@x.com", password = TestApiFactory.Password });
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        Assert.Equal("email_not_verified", (await Json(res)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_wrong_password_does_not_reveal_the_account_is_unverified()
    {
        await RegisterAsync("ev-enum@x.com");
        var res = await Client().PostAsJsonAsync("/api/auth/login", new { email = "ev-enum@x.com", password = "Wrong-Password-1" });
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task The_link_confirms_the_address_and_signs_in_once()
    {
        await RegisterAsync("ev-ok@x.com");
        var (token, email) = LinkFrom("ev-ok@x.com");

        var verify = await Client().PostAsJsonAsync("/api/auth/verify-email", new { email, token });
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        var auth = await TestApiFactory.ReadAuth(verify);
        Assert.Equal(HttpStatusCode.OK, (await _f.ClientFor(auth.Token).GetAsync("/api/clinic")).StatusCode);

        var login = await Client().PostAsJsonAsync("/api/auth/login", new { email, password = TestApiFactory.Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        // The same link cannot be replayed to mint another session
        var replay = await Client().PostAsJsonAsync("/api/auth/verify-email", new { email, token });
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
    }

    [Fact]
    public async Task A_tampered_or_foreign_token_is_rejected()
    {
        await RegisterAsync("ev-bad@x.com");
        await RegisterAsync("ev-bad2@x.com");
        var (otherToken, _) = LinkFrom("ev-bad2@x.com");

        var bad = await Client().PostAsJsonAsync("/api/auth/verify-email", new { email = "ev-bad@x.com", token = "nope" });
        var foreign = await Client().PostAsJsonAsync("/api/auth/verify-email", new { email = "ev-bad@x.com", token = otherToken });
        var unknown = await Client().PostAsJsonAsync("/api/auth/verify-email", new { email = "nobody@x.com", token = "x" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, foreign.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
    }

    [Fact]
    public async Task Resend_mails_a_fresh_link_without_revealing_whether_the_address_exists()
    {
        await RegisterAsync("ev-resend@x.com");
        var before = _f.Email.Sent.Count(m => m.To == "ev-resend@x.com");

        var known = await Client().PostAsJsonAsync("/api/auth/resend-verification", new { email = "ev-resend@x.com" });
        var unknown = await Client().PostAsJsonAsync("/api/auth/resend-verification", new { email = "ev-ghost@x.com" });

        Assert.Equal(HttpStatusCode.OK, known.StatusCode);
        Assert.Equal(HttpStatusCode.OK, unknown.StatusCode);
        Assert.Equal((await Json(known)).GetProperty("message").GetString(), (await Json(unknown)).GetProperty("message").GetString());
        Assert.Equal(before + 1, _f.Email.Sent.Count(m => m.To == "ev-resend@x.com"));
        Assert.DoesNotContain(_f.Email.Sent, m => m.To == "ev-ghost@x.com");

        var (token, email) = LinkFrom("ev-resend@x.com");
        Assert.Equal(HttpStatusCode.OK, (await Client().PostAsJsonAsync("/api/auth/verify-email", new { email, token })).StatusCode);
    }

    [Fact]
    public async Task The_email_is_written_in_the_request_language()
    {
        await RegisterAsync("ev-es@x.com", "es");
        var mail = _f.Email.Sent.Last(m => m.To == "ev-es@x.com");
        Assert.Equal("Confirma tu correo en MedFlow", mail.Subject);
        Assert.Contains("Confirmar mi correo", mail.Body);

        await RegisterAsync("ev-en@x.com", "en");
        Assert.Equal("Confirm your email for MedFlow", _f.Email.Sent.Last(m => m.To == "ev-en@x.com").Subject);
    }

    [Fact]
    public async Task Invited_staff_are_already_verified()
    {
        var owner = await _f.RegisterDoctorViaLinkAsync("ev-owner@x.com", Client);
        var token = await _f.InviteStaffAsync(owner.Token, "ev-staff@x.com", "Receptionist");
        var res = await _f.AcceptStaffAsync(token, "ev-staff@x.com", "Sta", "Ff");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }
}

internal static class VerifyFactoryExtensions
{
    /// <summary>Registers through the real flow and follows the emailed link.</summary>
    public static async Task<AuthResult> RegisterDoctorViaLinkAsync(this TestApiFactory f, string email, Func<string, HttpClient> client)
    {
        await client("en").PostAsJsonAsync("/api/auth/register",
            new { email, password = TestApiFactory.Password, firstName = "Doc", lastName = "Tor", specialty = "GP" });
        var mail = f.Email.Sent.Last(m => m.To == email);
        var token = System.Net.WebUtility.UrlDecode(Regex.Match(mail.Body, @"token=([^&""]+)").Groups[1].Value);
        var res = await client("en").PostAsJsonAsync("/api/auth/verify-email", new { email, token });
        res.EnsureSuccessStatusCode();
        return await TestApiFactory.ReadAuth(res);
    }
}
