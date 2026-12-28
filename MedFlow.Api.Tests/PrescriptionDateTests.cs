using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace MedFlow.Api.Tests;

/// <summary>Issue #76: expiry must follow the issue date, and the issue date cannot be in the future.</summary>
public class PrescriptionDateTests : IClassFixture<TestApiFactory>
{
    private readonly TestApiFactory _f;
    public PrescriptionDateTests(TestApiFactory f) => _f = f;

    private static string Day(int offset) => DateOnly.FromDateTime(DateTime.UtcNow.AddDays(offset)).ToString("yyyy-MM-dd");

    private static object Body(int patientId, string issued, string expiry) => new
    {
        patientId, drugName = "Amoxicillin", dosage = "500mg", frequency = "3x daily",
        issuedDate = issued, expiryDate = expiry, refillsRemaining = 1
    };

    private async Task<(string Token, int PatientId)> SetupAsync(string tag)
    {
        var doc = await _f.RegisterDoctorAsync($"rxd-{tag}@x.com");
        return (doc.Token, await _f.CreatePatientAsync(doc.Token, $"rxd-p-{tag}@x.com"));
    }

    [Fact]
    public async Task Create_rejects_expiry_before_or_on_the_issue_date()
    {
        var (token, pid) = await SetupAsync("exp");
        foreach (var expiry in new[] { Day(-1), Day(0) })
        {
            var res = await _f.ClientFor(token).PostAsJsonAsync("/api/prescriptions", Body(pid, Day(0), expiry));
            Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
            var json = await res.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(json.GetProperty("errors").TryGetProperty("expiryDate", out _));
        }
    }

    [Fact]
    public async Task Create_rejects_an_issue_date_in_the_future()
    {
        var (token, pid) = await SetupAsync("fut");
        var res = await _f.ClientFor(token).PostAsJsonAsync("/api/prescriptions", Body(pid, Day(30), Day(60)));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(json.GetProperty("errors").TryGetProperty("issuedDate", out _));
    }

    [Fact]
    public async Task Create_accepts_today_and_a_backdated_issue_date()
    {
        var (token, pid) = await SetupAsync("ok");
        Assert.Equal(HttpStatusCode.Created, (await _f.ClientFor(token).PostAsJsonAsync("/api/prescriptions", Body(pid, Day(0), Day(30)))).StatusCode);
        // a second, different drug for the same patient (the same drug twice is flagged as a duplicate)
        var other = new { patientId = pid, drugName = "Paracetamol", dosage = "500mg", frequency = "3x daily", issuedDate = Day(-10), expiryDate = Day(20), refillsRemaining = 1 };
        Assert.Equal(HttpStatusCode.Created, (await _f.ClientFor(token).PostAsJsonAsync("/api/prescriptions", other)).StatusCode);
    }

    [Fact]
    public async Task Message_is_localized_in_spanish()
    {
        var (token, pid) = await SetupAsync("es");
        var c = _f.ClientFor(token);
        c.DefaultRequestHeaders.Add("Accept-Language", "es");
        var res = await c.PostAsJsonAsync("/api/prescriptions", Body(pid, Day(0), Day(-1)));
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("posterior", json.GetProperty("errors").GetProperty("expiryDate")[0].GetString());
    }

    [Fact]
    public async Task Update_rejects_an_expiry_not_after_the_stored_issue_date_but_allows_other_edits()
    {
        var (token, pid) = await SetupAsync("upd");
        var c = _f.ClientFor(token);
        var created = await (await c.PostAsJsonAsync("/api/prescriptions", Body(pid, Day(-5), Day(30)))).Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetInt32();

        object Put(string expiry, string drug) => new
        {
            drugName = drug, dosage = "500mg", frequency = "3x daily", expiryDate = expiry, refillsRemaining = 1, status = "Active"
        };

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync($"/api/prescriptions/{id}", Put(Day(-5), "Amoxicillin"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PutAsJsonAsync($"/api/prescriptions/{id}", Put(Day(30), "Renamed"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PutAsJsonAsync($"/api/prescriptions/{id}", Put(Day(45), "Renamed"))).StatusCode);
    }
}
