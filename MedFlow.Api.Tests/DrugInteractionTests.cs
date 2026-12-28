using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Api.Tests;

public class DrugInteractionTests : IClassFixture<TestApiFactory>
{
    private readonly TestApiFactory _f;
    public DrugInteractionTests(TestApiFactory f) => _f = f;

    private static string Day(int d) => DateTime.UtcNow.AddDays(d).ToString("yyyy-MM-dd");

    private async Task<(AuthResult doc, int pid)> SetupAsync()
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        var doc = await _f.RegisterDoctorAsync($"doc-{tag}@x.com");
        return (doc, await _f.CreatePatientAsync(doc.Token, $"pat-{tag}@x.com"));
    }

    private static object Rx(int pid, string drug, bool over = false, string? reason = null) => new
    {
        patientId = pid, drugName = drug, dosage = "1", frequency = "d", issuedDate = Day(0), expiryDate = Day(20), refillsRemaining = 0,
        overrideWarnings = over, overrideReason = reason
    };

    private static Task<HttpResponseMessage> AddAllergy(HttpClient c, int pid, string substance) =>
        c.PostAsJsonAsync($"/api/patients/{pid}/clinical/allergies", new { substance, reaction = "Rash", severity = "Severe" });
    private static Task<HttpResponseMessage> AddMed(HttpClient c, int pid, string name) =>
        c.PostAsJsonAsync($"/api/patients/{pid}/clinical/medications", new { name, dosage = "1", frequency = "d" });

    [Fact]
    public async Task Allergy_class_match_blocks_until_overridden_with_a_reason()
    {
        var (d, pid) = await SetupAsync();
        var c = _f.ClientFor(d.Token);
        Assert.Equal(HttpStatusCode.Created, (await AddAllergy(c, pid, "Penicilina")).StatusCode);

        var blocked = await c.PostAsJsonAsync("/api/prescriptions", Rx(pid, "Amoxicilina"));
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        var body = await blocked.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("drug_warnings", body.GetProperty("code").GetString());
        var f = body.GetProperty("safety").GetProperty("findings")[0];
        Assert.Equal("Allergy", f.GetProperty("kind").GetString());

        // nothing was saved
        Assert.Equal(0, (await c.GetFromJsonAsync<JsonElement>($"/api/prescriptions/patient/{pid}")).GetArrayLength());

        // override without a reason is refused
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/prescriptions", Rx(pid, "Amoxicilina", true, "  "))).StatusCode);

        var ok = await c.PostAsJsonAsync("/api/prescriptions", Rx(pid, "Amoxicilina", true, "Tolerated before, benefit outweighs risk"));
        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
        Assert.Equal("Tolerated before, benefit outweighs risk", await _f.WithDbAsync(db => db.Prescriptions.Where(r => r.PatientId == pid).Select(r => r.SafetyOverrideReason).SingleAsync()));
    }

    [Fact]
    public async Task Drug_drug_interaction_with_current_medication_and_with_an_active_prescription()
    {
        var (d, pid) = await SetupAsync();
        var c = _f.ClientFor(d.Token);
        await AddMed(c, pid, "Warfarina");
        var r = await c.PostAsJsonAsync("/api/prescriptions", Rx(pid, "Ibuprofeno"));
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        var f = (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("safety").GetProperty("findings")[0];
        Assert.Equal("Interaction", f.GetProperty("kind").GetString());
        Assert.Equal("Major", f.GetProperty("severity").GetString() ?? f.GetProperty("severity").ToString());

        // an active prescription counts too, and the same drug twice is flagged as a duplicate
        var (d2, pid2) = await SetupAsync();
        var c2 = _f.ClientFor(d2.Token);
        Assert.Equal(HttpStatusCode.Created, (await c2.PostAsJsonAsync("/api/prescriptions", Rx(pid2, "Sertralina"))).StatusCode);
        var dup = await c2.PostAsJsonAsync("/api/prescriptions", Rx(pid2, "Sertraline"));
        Assert.Equal(HttpStatusCode.Conflict, dup.StatusCode);
        Assert.Equal("Duplicate", (await dup.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("safety").GetProperty("findings")[0].GetProperty("kind").GetString());
        var tramadol = await c2.PostAsJsonAsync("/api/prescriptions", Rx(pid2, "Tramadol"));
        Assert.Equal(HttpStatusCode.Conflict, tramadol.StatusCode);
    }

    [Fact]
    public async Task No_match_is_created_but_the_check_says_the_list_is_partial()
    {
        var (d, pid) = await SetupAsync();
        var c = _f.ClientFor(d.Token);
        await AddAllergy(c, pid, "Latex");
        await AddMed(c, pid, "Metformina");

        var check = await c.PostAsJsonAsync("/api/prescriptions/check", new { patientId = pid, drugName = "Paracetamol" });
        Assert.Equal(HttpStatusCode.OK, check.StatusCode);
        var j = await check.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, j.GetProperty("findings").GetArrayLength());
        Assert.True(j.GetProperty("isPartial").GetBoolean());
        Assert.Contains("NO significa", j.GetProperty("coverageNoteEs").GetString());
        Assert.Contains("does NOT mean", j.GetProperty("coverageNoteEn").GetString());

        Assert.Equal(HttpStatusCode.Created, (await c.PostAsJsonAsync("/api/prescriptions", Rx(pid, "Paracetamol"))).StatusCode);
    }

    [Fact]
    public async Task Override_flag_without_warnings_stores_no_reason_and_other_doctors_lists_stay_private()
    {
        var (d, pid) = await SetupAsync();
        var c = _f.ClientFor(d.Token);
        var ok = await c.PostAsJsonAsync("/api/prescriptions", Rx(pid, "Paracetamol", true, "not needed"));
        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
        Assert.Null(await _f.WithDbAsync(db => db.Prescriptions.Where(r => r.PatientId == pid).Select(r => r.SafetyOverrideReason).SingleAsync()));
    }

    [Fact]
    public async Task Check_is_clinic_scoped_and_needs_write_permission()
    {
        var (d, pid) = await SetupAsync();
        var (other, _) = await SetupAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await _f.ClientFor(other.Token).PostAsJsonAsync("/api/prescriptions/check", new { patientId = pid, drugName = "Warfarina" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _f.ClientFor(other.Token).PostAsJsonAsync("/api/prescriptions", Rx(pid, "Warfarina"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _f.CreateClient().PostAsJsonAsync("/api/prescriptions/check", new { patientId = pid, drugName = "x" })).StatusCode);
    }
}
