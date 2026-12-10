using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MedFlow.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Api.Tests;

public class PatientDateOfBirthTests : IClassFixture<TestApiFactory>
{
    private readonly TestApiFactory _f;
    public PatientDateOfBirthTests(TestApiFactory f) => _f = f;

    private static object Body(string email, string dob) => new
    {
        firstName = "Pat", lastName = "Ient", dateOfBirth = dob, gender = "Male", bloodType = "OPos", email, phone = "555-0000"
    };

    private static string Day(int offset) => DateOnly.FromDateTime(DateTime.UtcNow.AddDays(offset)).ToString("yyyy-MM-dd");

    [Theory]
    [InlineData("future", 365)]
    [InlineData("far-future", 27000)]
    [InlineData("two-days-ahead", 2)]
    public async Task Create_rejects_a_future_date_of_birth(string tag, int daysAhead)
    {
        var doc = await _f.RegisterDoctorAsync($"dob-{tag}@x.com");
        var res = await _f.ClientFor(doc.Token).PostAsJsonAsync("/api/patients", Body($"p-{tag}@x.com", Day(daysAhead)));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(json.GetProperty("errors").TryGetProperty("dateOfBirth", out _));
    }

    [Fact]
    public async Task Create_rejects_a_date_of_birth_before_1900()
    {
        var doc = await _f.RegisterDoctorAsync("dob-old@x.com");
        var res = await _f.ClientFor(doc.Token).PostAsJsonAsync("/api/patients", Body("p-old@x.com", "1899-12-31"));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Theory]
    [InlineData("1900-01-01")]
    [InlineData("1985-04-12")]
    public async Task Create_accepts_boundary_and_ordinary_dates(string dob)
    {
        var doc = await _f.RegisterDoctorAsync($"dob-ok-{dob}@x.com");
        var res = await _f.ClientFor(doc.Token).PostAsJsonAsync("/api/patients", Body($"p-ok-{dob}@x.com", dob));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
    }

    [Fact]
    public async Task Create_accepts_a_newborn_born_today()
    {
        var doc = await _f.RegisterDoctorAsync("dob-today@x.com");
        var res = await _f.ClientFor(doc.Token).PostAsJsonAsync("/api/patients", Body("p-today@x.com", Day(0)));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, json.GetProperty("age").GetInt32());
    }

    [Fact]
    public async Task Update_rejects_an_invalid_date_of_birth_and_keeps_the_record()
    {
        var doc = await _f.RegisterDoctorAsync("dob-upd@x.com");
        var id = await _f.CreatePatientAsync(doc.Token, "p-upd@x.com");
        var res = await _f.ClientFor(doc.Token).PutAsJsonAsync($"/api/patients/{id}", new
        {
            firstName = "Pat", lastName = "Ient", dateOfBirth = Day(400), gender = "Male", bloodType = "OPos",
            status = "Active", email = "p-upd@x.com", phone = "555-0000"
        });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var stored = await _f.WithDbAsync(db => db.Patients.AsNoTracking().FirstAsync(p => p.Id == id));
        Assert.Equal(new DateOnly(1990, 1, 1), stored.DateOfBirth);
    }

    [Fact]
    public async Task Error_message_follows_the_requested_language()
    {
        var doc = await _f.RegisterDoctorAsync("dob-lang@x.com");
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/patients") { Content = JsonContent.Create(Body("p-lang@x.com", Day(365))) };
        req.Headers.AcceptLanguage.ParseAdd("en");
        var client = _f.ClientFor(doc.Token);
        var json = await (await client.SendAsync(req)).Content.ReadFromJsonAsync<JsonElement>();
        var msg = json.GetProperty("errors").GetProperty("dateOfBirth")[0].GetString();
        Assert.Contains("date of birth", msg, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_future_date_of_birth_never_yields_a_negative_age()
    {
        var p = new Patient { DateOfBirth = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(50)) };
        Assert.Equal(0, p.Age);
    }
}
