using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Api.Tests;

/// <summary>Issue #63: first-login wizard (clinic profile, logo) and removable sample data.</summary>
public class OnboardingTests : IClassFixture<TestApiFactory>
{
    private readonly TestApiFactory _f;
    public OnboardingTests(TestApiFactory f) => _f = f;

    private static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    private static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0 };

    private static MultipartFormDataContent FileContent(byte[] bytes, string name = "logo.png", string type = "image/png")
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(type);
        return new MultipartFormDataContent { { file, "file", name } };
    }

    [Fact]
    public async Task A_new_clinic_starts_unfinished_and_complete_marks_it_done()
    {
        var owner = await _f.RegisterDoctorAsync("ob-new@x.com");
        var c = _f.ClientFor(owner.Token);
        Assert.False((await Json(await c.GetAsync("/api/clinic"))).GetProperty("onboardingCompleted").GetBoolean());

        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync("/api/clinic/onboarding/complete", null)).StatusCode);
        Assert.True((await Json(await c.GetAsync("/api/clinic"))).GetProperty("onboardingCompleted").GetBoolean());
    }

    [Fact]
    public async Task Profile_round_trips()
    {
        var owner = await _f.RegisterDoctorAsync("ob-profile@x.com");
        var c = _f.ClientFor(owner.Token);
        var res = await c.PutAsJsonAsync("/api/clinic/profile", new
        {
            name = "Clínica Sol", address = "Calle Mayor 1, Madrid", taxId = "B-12345678", specialty = "Pediatría",
            language = "en", openingTime = "09:00", closingTime = "17:30", workingDays = new[] { 1, 2, 3, 4, 5 }
        });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        var p = await Json(await c.GetAsync("/api/clinic/profile"));
        Assert.Equal("Clínica Sol", p.GetProperty("name").GetString());
        Assert.Equal("B-12345678", p.GetProperty("taxId").GetString());
        Assert.Equal("en", p.GetProperty("language").GetString());
        Assert.Equal("09:00", p.GetProperty("openingTime").GetString());
        Assert.Equal(5, p.GetProperty("workingDays").GetArrayLength());
    }

    [Theory]
    [InlineData("taxId", "<script>")]
    [InlineData("language", "fr")]
    [InlineData("address", "too-long")]
    public async Task Invalid_profile_values_are_rejected(string field, string value)
    {
        var owner = await _f.RegisterDoctorAsync($"ob-bad-{field}@x.com");
        var body = new Dictionary<string, object?> { ["name"] = "Ok" };
        body[field] = field == "address" ? new string('a', 301) : value;
        var res = await _f.ClientFor(owner.Token).PutAsJsonAsync("/api/clinic/profile", body);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Theory]
    [InlineData("17:00", "09:00")]
    [InlineData("9am", "5pm")]
    [InlineData("09:00", null)]
    public async Task Invalid_hours_are_rejected(string opening, string? closing)
    {
        var owner = await _f.RegisterDoctorAsync($"ob-hours-{Guid.NewGuid():N}@x.com");
        var res = await _f.ClientFor(owner.Token).PutAsJsonAsync("/api/clinic/profile",
            new { name = "Ok", openingTime = opening, closingTime = closing, workingDays = new[] { 1 } });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Only_the_owner_can_change_the_profile_but_staff_can_read_it()
    {
        var owner = await _f.RegisterDoctorAsync("ob-owner@x.com");
        var staff = await _f.JoinStaffAsync(owner.Token, "ob-staff@x.com", "Receptionist");
        var s = _f.ClientFor(staff.Token);
        Assert.Equal(HttpStatusCode.OK, (await s.GetAsync("/api/clinic/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.PutAsJsonAsync("/api/clinic/profile", new { name = "Hacked" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.PostAsync("/api/clinic/sample-data", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.PostAsync("/api/clinic/onboarding/complete", null)).StatusCode);
    }

    [Fact]
    public async Task Logo_upload_serve_and_remove()
    {
        var owner = await _f.RegisterDoctorAsync("ob-logo@x.com");
        var c = _f.ClientFor(owner.Token);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/clinic/logo")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await c.PutAsync("/api/clinic/logo", FileContent(Png))).StatusCode);
        var got = await c.GetAsync("/api/clinic/logo");
        Assert.Equal("image/png", got.Content.Headers.ContentType!.MediaType);
        Assert.Equal(Png, await got.Content.ReadAsByteArrayAsync());
        Assert.True((await Json(await c.GetAsync("/api/clinic/profile"))).GetProperty("hasLogo").GetBoolean());

        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync("/api/clinic/logo")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/clinic/logo")).StatusCode);
    }

    [Fact]
    public async Task Logo_must_really_be_an_image_and_small()
    {
        var owner = await _f.RegisterDoctorAsync("ob-logo-bad@x.com");
        var c = _f.ClientFor(owner.Token);
        // Declared as PNG but the bytes are HTML
        var html = System.Text.Encoding.UTF8.GetBytes("<html><script>alert(1)</script></html>");
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsync("/api/clinic/logo", FileContent(html))).StatusCode);
        // SVG can carry script, so it is refused too
        var svg = System.Text.Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg'><script/></svg>");
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsync("/api/clinic/logo", FileContent(svg, "l.svg", "image/svg+xml"))).StatusCode);
        // Too large
        var big = new byte[300 * 1024]; Png.CopyTo(big, 0);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsync("/api/clinic/logo", FileContent(big))).StatusCode);
    }

    [Fact]
    public async Task A_logo_is_private_to_its_clinic()
    {
        var a = await _f.RegisterDoctorAsync("ob-iso-a@x.com");
        var b = await _f.RegisterDoctorAsync("ob-iso-b@x.com");
        await _f.ClientFor(a.Token).PutAsync("/api/clinic/logo", FileContent(Png));
        Assert.Equal(HttpStatusCode.NotFound, (await _f.ClientFor(b.Token).GetAsync("/api/clinic/logo")).StatusCode);
    }

    [Fact]
    public async Task Sample_data_can_be_added_once_and_removed_in_one_step()
    {
        var owner = await _f.RegisterDoctorAsync("ob-sample@x.com");
        var c = _f.ClientFor(owner.Token);
        var own = await _f.CreatePatientAsync(owner.Token, "real@x.com", "Real");

        var add = await Json(await c.PostAsync("/api/clinic/sample-data", null));
        Assert.Equal(4, add.GetProperty("samplePatients").GetInt32());
        // Second call is a no-op
        Assert.Equal(4, (await Json(await c.PostAsync("/api/clinic/sample-data", null))).GetProperty("samplePatients").GetInt32());

        var list = await Json(await c.GetAsync("/api/patients?pageSize=50"));
        Assert.Equal(5, list.GetProperty("totalCount").GetInt32());
        var appts = await Json(await c.GetAsync("/api/appointments?pageSize=50"));
        Assert.Equal(4, appts.GetProperty("totalCount").GetInt32());
        Assert.Equal(4, (await Json(await c.GetAsync("/api/clinic/profile"))).GetProperty("samplePatients").GetInt32());

        var removed = await Json(await c.DeleteAsync("/api/clinic/sample-data"));
        Assert.Equal(4, removed.GetProperty("removed").GetInt32());
        Assert.Equal(1, (await Json(await c.GetAsync("/api/patients?pageSize=50"))).GetProperty("totalCount").GetInt32());
        Assert.Equal(0, (await Json(await c.GetAsync("/api/appointments?pageSize=50"))).GetProperty("totalCount").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/api/patients/{own}")).StatusCode);
    }

    [Fact]
    public async Task Removing_sample_data_never_touches_another_clinic()
    {
        var a = await _f.RegisterDoctorAsync("ob-rm-a@x.com");
        var b = await _f.RegisterDoctorAsync("ob-rm-b@x.com");
        await _f.ClientFor(a.Token).PostAsync("/api/clinic/sample-data", null);
        await _f.ClientFor(b.Token).PostAsync("/api/clinic/sample-data", null);

        await _f.ClientFor(a.Token).DeleteAsync("/api/clinic/sample-data");
        Assert.Equal(0, (await Json(await _f.ClientFor(a.Token).GetAsync("/api/patients?pageSize=50"))).GetProperty("totalCount").GetInt32());
        Assert.Equal(4, (await Json(await _f.ClientFor(b.Token).GetAsync("/api/patients?pageSize=50"))).GetProperty("totalCount").GetInt32());
    }
}
