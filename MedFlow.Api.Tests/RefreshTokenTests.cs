using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MedFlow.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Api.Tests;

/// <summary>Issue #69: refresh tokens are stored hashed, rotate on use, and can be revoked.</summary>
public class RefreshTokenTests : IClassFixture<TestApiFactory>
{
    private readonly TestApiFactory _f;
    public RefreshTokenTests(TestApiFactory f) => _f = f;

    private record Session(string Access, string Refresh, string UserId);

    private async Task<Session> LoginAsync(string email)
    {
        var res = await _f.CreateClient().PostAsJsonAsync("/api/auth/login", new { email, password = TestApiFactory.Password });
        res.EnsureSuccessStatusCode();
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();
        return new(json.GetProperty("token").GetString()!, json.GetProperty("refreshToken").GetString()!, json.GetProperty("user").GetProperty("id").GetString()!);
    }

    private async Task<Session> NewUserAsync(string tag)
    {
        var email = $"rt-{tag}@x.com";
        await _f.RegisterDoctorAsync(email);
        return await LoginAsync(email);
    }

    private Task<HttpResponseMessage> Refresh(string token) =>
        _f.CreateClient().PostAsJsonAsync("/api/auth/refresh", new { refreshToken = token });

    [Fact]
    public async Task Refresh_returns_working_tokens_and_the_old_refresh_token_stops_working()
    {
        var s = await NewUserAsync("rotate");
        var res = await Refresh(s.Refresh);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();
        var newAccess = json.GetProperty("token").GetString()!;
        var newRefresh = json.GetProperty("refreshToken").GetString()!;
        Assert.NotEqual(s.Refresh, newRefresh);

        Assert.Equal(HttpStatusCode.OK, (await _f.ClientFor(newAccess).GetAsync("/api/patients")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(s.Refresh)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Refresh(newRefresh)).StatusCode);
    }

    [Fact]
    public async Task Only_a_hash_is_stored()
    {
        var s = await NewUserAsync("hash");
        var stored = await _f.WithDbAsync(db => db.RefreshTokens.Where(t => t.UserId == s.UserId).Select(t => t.TokenHash).ToListAsync());
        Assert.NotEmpty(stored);
        Assert.DoesNotContain(s.Refresh, stored);
        Assert.Contains(RefreshTokenService.Hash(s.Refresh), stored);
    }

    [Fact]
    public async Task Reusing_a_rotated_token_after_the_grace_period_revokes_the_whole_family()
    {
        var s = await NewUserAsync("reuse");
        var next = (await (await Refresh(s.Refresh)).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("refreshToken").GetString()!;

        // Age the rotation so it no longer looks like two tabs racing
        await _f.WithDbAsync(async db =>
        {
            var hash = RefreshTokenService.Hash(s.Refresh);
            (await db.RefreshTokens.FirstAsync(t => t.TokenHash == hash)).RevokedAt = DateTime.UtcNow.AddMinutes(-5);
            await db.SaveChangesAsync();
            return 0;
        });

        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(s.Refresh)).StatusCode); // theft signal
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(next)).StatusCode);      // the thief's and victim's chain both end
    }

    [Fact]
    public async Task A_quick_repeat_of_a_rotated_token_is_rejected_without_ending_the_session()
    {
        var s = await NewUserAsync("race");
        var next = (await (await Refresh(s.Refresh)).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("refreshToken").GetString()!;
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(s.Refresh)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Refresh(next)).StatusCode);
    }

    [Fact]
    public async Task Expired_unknown_and_empty_tokens_are_rejected()
    {
        var s = await NewUserAsync("expired");
        await _f.WithDbAsync(async db =>
        {
            var hash = RefreshTokenService.Hash(s.Refresh);
            (await db.RefreshTokens.FirstAsync(t => t.TokenHash == hash)).ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
            return 0;
        });
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(s.Refresh)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh("not-a-real-token")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh("")).StatusCode);
    }

    [Fact]
    public async Task Logout_ends_only_that_sign_in()
    {
        var email = "rt-logout@x.com";
        await _f.RegisterDoctorAsync(email);
        var a = await LoginAsync(email);
        var b = await LoginAsync(email);

        Assert.Equal(HttpStatusCode.NoContent, (await _f.CreateClient().PostAsJsonAsync("/api/auth/logout", new { refreshToken = a.Refresh })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(a.Refresh)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Refresh(b.Refresh)).StatusCode);
        // Unknown token: still a clean success so the client can always clear its session
        Assert.Equal(HttpStatusCode.NoContent, (await _f.CreateClient().PostAsJsonAsync("/api/auth/logout", new { refreshToken = "nope" })).StatusCode);
    }

    [Fact]
    public async Task Logout_all_ends_every_sign_in_of_the_user_only()
    {
        var email = "rt-all@x.com";
        await _f.RegisterDoctorAsync(email);
        var a = await LoginAsync(email);
        var b = await LoginAsync(email);
        var other = await NewUserAsync("all-other");

        Assert.Equal(HttpStatusCode.Unauthorized, (await _f.CreateClient().PostAsync("/api/auth/logout-all", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _f.ClientFor(a.Access).PostAsync("/api/auth/logout-all", null)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(a.Refresh)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(b.Refresh)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Refresh(other.Refresh)).StatusCode);
    }

    [Fact]
    public async Task A_locked_out_account_cannot_refresh()
    {
        var s = await NewUserAsync("locked");
        await _f.WithDbAsync(async db =>
        {
            var user = await db.Users.FirstAsync(u => u.Id == s.UserId);
            user.LockoutEnabled = true;
            user.LockoutEnd = DateTimeOffset.UtcNow.AddHours(1);
            await db.SaveChangesAsync();
            return 0;
        });
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(s.Refresh)).StatusCode);
    }

    [Fact]
    public async Task Access_token_lifetime_matches_the_configured_expiry()
    {
        var res = await _f.CreateClient().PostAsJsonAsync("/api/auth/register", new
        {
            email = "rt-expiry@x.com", password = TestApiFactory.Password, firstName = "A", lastName = "B", specialty = "GP"
        });
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();
        var expires = json.GetProperty("expires").GetDateTime().ToUniversalTime();
        Assert.InRange((expires - DateTime.UtcNow).TotalMinutes, 0, 61);
    }
}
