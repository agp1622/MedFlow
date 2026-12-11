using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MedFlow.Infrastructure.Identity;

namespace MedFlow.Api.Tests;

/// <summary>Issue #69: an Owner can require two-step verification for every staff member of the clinic.</summary>
public class ClinicRequireTwoFactorTests : IClassFixture<TestApiFactory>
{
    private readonly TestApiFactory _f;
    public ClinicRequireTwoFactorTests(TestApiFactory f) => _f = f;

    private static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    private async Task EnrollAsync(string token)
    {
        var client = _f.ClientFor(token);
        var setup = await client.PostAsync("/api/account/2fa/setup", null);
        setup.EnsureSuccessStatusCode();
        var key = (await Json(setup)).GetProperty("sharedKey").GetString()!;
        var code = TotpVerifier.Compute(TotpVerifier.DecodeBase32(key)!, TotpVerifier.CurrentStep(DateTimeOffset.UtcNow));
        (await client.PostAsJsonAsync("/api/account/2fa/enable", new { code })).EnsureSuccessStatusCode();
    }

    private Task<HttpResponseMessage> SetRequired(string token, bool required) =>
        _f.ClientFor(token).PutAsJsonAsync("/api/clinic/security", new { requireTwoFactor = required });

    [Fact]
    public async Task Owner_must_have_two_factor_before_requiring_it()
    {
        var owner = await _f.RegisterDoctorAsync("rq-owner1@x.com");
        var res = await SetRequired(owner.Token, true);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);

        await EnrollAsync(owner.Token);
        var ok = await SetRequired(owner.Token, true);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.True((await Json(ok)).GetProperty("requireTwoFactor").GetBoolean());
        Assert.True((await Json(await _f.ClientFor(owner.Token).GetAsync("/api/clinic"))).GetProperty("requireTwoFactor").GetBoolean());
    }

    [Fact]
    public async Task Only_those_who_manage_staff_can_change_it()
    {
        var owner = await _f.RegisterDoctorAsync("rq-owner2@x.com");
        await EnrollAsync(owner.Token);
        var nurse = await _f.JoinStaffAsync(owner.Token, "rq-nurse2@x.com", "Nurse");
        Assert.Equal(HttpStatusCode.Forbidden, (await SetRequired(nurse.Token, true)).StatusCode);
    }

    [Fact]
    public async Task Staff_without_two_factor_are_limited_to_setup_until_they_enable_it()
    {
        var owner = await _f.RegisterDoctorAsync("rq-owner3@x.com");
        await EnrollAsync(owner.Token);
        var doctor = await _f.JoinStaffAsync(owner.Token, "rq-doc3@x.com", "Doctor");

        // Before the requirement: normal access
        Assert.Equal(HttpStatusCode.OK, (await _f.ClientFor(doctor.Token).GetAsync("/api/patients")).StatusCode);

        (await SetRequired(owner.Token, true)).EnsureSuccessStatusCode();

        var blocked = await _f.ClientFor(doctor.Token).GetAsync("/api/patients");
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Equal("two_factor_required", (await Json(blocked)).GetProperty("code").GetString());

        // Still reachable: learning about the requirement and setting up
        Assert.Equal(HttpStatusCode.OK, (await _f.ClientFor(doctor.Token).GetAsync("/api/clinic")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _f.ClientFor(doctor.Token).GetAsync("/api/account/2fa")).StatusCode);

        // The owner, who has it, keeps working
        Assert.Equal(HttpStatusCode.OK, (await _f.ClientFor(owner.Token).GetAsync("/api/patients")).StatusCode);

        await EnrollAsync(doctor.Token);
        Assert.Equal(HttpStatusCode.OK, (await _f.ClientFor(doctor.Token).GetAsync("/api/patients")).StatusCode);
    }

    [Fact]
    public async Task Turning_the_requirement_off_restores_access()
    {
        var owner = await _f.RegisterDoctorAsync("rq-owner4@x.com");
        await EnrollAsync(owner.Token);
        var nurse = await _f.JoinStaffAsync(owner.Token, "rq-nurse4@x.com", "Nurse");
        (await SetRequired(owner.Token, true)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.ClientFor(nurse.Token).GetAsync("/api/patients")).StatusCode);

        (await SetRequired(owner.Token, false)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await _f.ClientFor(nurse.Token).GetAsync("/api/patients")).StatusCode);
    }

    [Fact]
    public async Task Other_clinics_are_not_affected_and_the_message_is_localized()
    {
        var owner = await _f.RegisterDoctorAsync("rq-owner5@x.com");
        await EnrollAsync(owner.Token);
        var nurse = await _f.JoinStaffAsync(owner.Token, "rq-nurse5@x.com", "Nurse");
        (await SetRequired(owner.Token, true)).EnsureSuccessStatusCode();

        var elsewhere = await _f.RegisterDoctorAsync("rq-other5@x.com");
        Assert.Equal(HttpStatusCode.OK, (await _f.ClientFor(elsewhere.Token).GetAsync("/api/patients")).StatusCode);

        var c = _f.ClientFor(nurse.Token);
        c.DefaultRequestHeaders.Add("Accept-Language", "es");
        Assert.Contains("dos pasos", (await Json(await c.GetAsync("/api/patients"))).GetProperty("error").GetString());
    }
}
