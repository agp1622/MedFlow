using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace MedFlow.Api.Tests;

/// <summary>Issue #71: import of mapped CSV rows with validation, duplicate detection and audit.</summary>
public class PatientImportTests : IClassFixture<TestApiFactory>
{
    private readonly TestApiFactory _f;
    public PatientImportTests(TestApiFactory f) => _f = f;

    private static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    private static object Row(string first = "Lucía", string last = "Fernández", string dob = "1984-03-10", string? email = null,
        string? gender = "Mujer", string? blood = "A+", string? condition = null) =>
        new { firstName = first, lastName = last, dateOfBirth = dob, gender, bloodType = blood, email, phone = "600000000", primaryCondition = condition };

    private Task<HttpResponseMessage> Preview(HttpClient c, params object[] rows) => c.PostAsJsonAsync("/api/patients/import/preview", new { rows });
    private Task<HttpResponseMessage> Import(HttpClient c, object[] rows, int[]? dups = null) =>
        c.PostAsJsonAsync("/api/patients/import", new { rows, importDuplicateRows = dups });

    private static async Task<int> PatientCount(HttpClient c) =>
        (await Json(await c.GetAsync("/api/patients?pageSize=200"))).GetProperty("totalCount").GetInt32();

    [Fact]
    public async Task Preview_reports_errors_per_row_and_saves_nothing()
    {
        var owner = await _f.RegisterDoctorAsync("imp-prev@x.com");
        var c = _f.ClientFor(owner.Token);
        var res = await Json(await Preview(c, Row(), Row(first: "", dob: "31/02/2000"), Row(first: "Ok", email: "not-an-email"), Row(first: "B", gender: "robot")));
        Assert.Equal(4, res.GetProperty("total").GetInt32());
        Assert.Equal(1, res.GetProperty("ok").GetInt32());
        Assert.Equal(3, res.GetProperty("errors").GetInt32());
        var rows = res.GetProperty("rows");
        var codes = rows[1].GetProperty("errors").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.Contains("firstNameRequired", codes);
        Assert.Contains("dateOfBirthInvalid", codes);
        Assert.Contains("emailInvalid", rows[2].GetProperty("errors").EnumerateArray().Select(e => e.GetString()));
        Assert.Contains("genderInvalid", rows[3].GetProperty("errors").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(0, await PatientCount(c));
    }

    [Fact]
    public async Task Valid_rows_are_created_in_the_callers_clinic_with_parsed_values()
    {
        var owner = await _f.RegisterDoctorAsync("imp-ok@x.com");
        var c = _f.ClientFor(owner.Token);
        var res = await Json(await Import(c, new[] { Row(dob: "10/03/1984", email: "lucia@example.com"), Row(first: "Mateo", last: "García", dob: "1971-05-02", gender: "Hombre", blood: "O-") }));
        Assert.Equal(2, res.GetProperty("imported").GetInt32());

        var list = await Json(await c.GetAsync("/api/patients?pageSize=50"));
        var lucia = list.GetProperty("items").EnumerateArray().Single(p => p.GetProperty("fullName").GetString()!.StartsWith("Lucía"));
        var detail = await Json(await c.GetAsync($"/api/patients/{lucia.GetProperty("id").GetInt32()}"));
        Assert.Equal("1984-03-10", detail.GetProperty("dateOfBirth").GetString());   // day-first
        Assert.Equal("Female", detail.GetProperty("gender").GetString());
        Assert.Equal("APos", detail.GetProperty("bloodType").GetString());
    }

    [Fact]
    public async Task Existing_patients_are_detected_by_email_and_by_name_with_birth_date_and_never_overwritten()
    {
        var owner = await _f.RegisterDoctorAsync("imp-dup@x.com");
        var c = _f.ClientFor(owner.Token);
        await Import(c, new[] { Row(email: "lucia@example.com", condition: "Original condition") });

        var rows = new[]
        {
            Row(first: "Someone", last: "Else", dob: "1999-01-01", email: "LUCIA@example.com"), // same email (case insensitive)
            Row(first: "lucia", last: "FERNANDEZ", dob: "1984-03-10"),                              // same name and DOB, accents and case ignored
            Row(first: "New", last: "Person", dob: "1990-01-01"),
        };
        var preview = await Json(await Preview(c, rows));
        Assert.Equal(2, preview.GetProperty("duplicates").GetInt32());
        Assert.Equal("email", preview.GetProperty("rows")[0].GetProperty("duplicateOf").GetProperty("reason").GetString());
        Assert.Equal("name", preview.GetProperty("rows")[1].GetProperty("duplicateOf").GetProperty("reason").GetString());

        var result = await Json(await Import(c, rows));
        Assert.Equal(1, result.GetProperty("imported").GetInt32());
        Assert.Equal(2, result.GetProperty("skippedDuplicates").GetInt32());
        Assert.Equal(2, await PatientCount(c));

        // The original record is unchanged
        var list = await Json(await c.GetAsync("/api/patients?pageSize=50"));
        var orig = list.GetProperty("items").EnumerateArray().Single(p => p.GetProperty("fullName").GetString() == "Lucía Fernández");
        var detail = await Json(await c.GetAsync($"/api/patients/{orig.GetProperty("id").GetInt32()}"));
        Assert.Equal("Original condition", detail.GetProperty("primaryCondition").GetString());
    }

    [Fact]
    public async Task A_duplicate_is_created_as_new_only_when_its_row_is_explicitly_approved()
    {
        var owner = await _f.RegisterDoctorAsync("imp-approve@x.com");
        var c = _f.ClientFor(owner.Token);
        await Import(c, new[] { Row() });
        var res = await Json(await Import(c, new[] { Row(), Row(first: "Other", dob: "1990-01-01") }, new[] { 1 }));
        Assert.Equal(2, res.GetProperty("imported").GetInt32());
        Assert.Equal(3, await PatientCount(c));
    }

    [Fact]
    public async Task Repeats_inside_the_file_are_skipped_even_if_approved()
    {
        var owner = await _f.RegisterDoctorAsync("imp-infile@x.com");
        var c = _f.ClientFor(owner.Token);
        var res = await Json(await Import(c, new[] { Row(), Row() }, new[] { 2 }));
        Assert.Equal(1, res.GetProperty("imported").GetInt32());
        Assert.Equal(1, res.GetProperty("skippedDuplicates").GetInt32());
    }

    [Fact]
    public async Task Another_clinics_patients_are_not_duplicates_and_stay_private()
    {
        var a = await _f.RegisterDoctorAsync("imp-iso-a@x.com");
        var b = await _f.RegisterDoctorAsync("imp-iso-b@x.com");
        await Import(_f.ClientFor(a.Token), new[] { Row(email: "same@example.com") });
        var res = await Json(await Import(_f.ClientFor(b.Token), new[] { Row(email: "same@example.com") }));
        Assert.Equal(1, res.GetProperty("imported").GetInt32());
        Assert.Equal(1, await PatientCount(_f.ClientFor(a.Token)));
        Assert.Equal(1, await PatientCount(_f.ClientFor(b.Token)));
    }

    [Fact]
    public async Task Each_created_patient_is_audited()
    {
        var owner = await _f.RegisterDoctorAsync("imp-audit@x.com");
        var c = _f.ClientFor(owner.Token);
        await Import(c, new[] { Row() });
        var list = await Json(await c.GetAsync("/api/patients?pageSize=50"));
        var id = list.GetProperty("items")[0].GetProperty("id").GetInt32();
        var log = await Json(await c.GetAsync($"/api/patients/{id}/audit-log?pageSize=50"));
        var items = log.GetProperty("items").EnumerateArray().ToList();
        Assert.Contains(items, i => i.GetProperty("action").GetString() == "Change" && i.GetProperty("itemKind").GetString() == "Patient");
    }

    [Fact]
    public async Task A_receptionist_can_import_but_clinical_columns_are_dropped()
    {
        var owner = await _f.RegisterDoctorAsync("imp-recep@x.com");
        var rec = await _f.JoinStaffAsync(owner.Token, "imp-recep-staff@x.com", "Receptionist");
        var res = await Import(_f.ClientFor(rec.Token), new[] { Row(blood: "A+", condition: "Secret diagnosis") });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var c = _f.ClientFor(owner.Token);
        var list = await Json(await c.GetAsync("/api/patients?pageSize=50"));
        var id = list.GetProperty("items")[0].GetProperty("id").GetInt32();
        var detail = await Json(await c.GetAsync($"/api/patients/{id}"));
        Assert.Equal("Unknown", detail.GetProperty("bloodType").GetString());
        Assert.True(detail.GetProperty("primaryCondition").ValueKind == JsonValueKind.Null);
    }

    [Fact]
    public async Task Nurses_cannot_import_and_bad_sizes_are_rejected()
    {
        var owner = await _f.RegisterDoctorAsync("imp-nurse@x.com");
        var nurse = await _f.JoinStaffAsync(owner.Token, "imp-nurse-staff@x.com", "Nurse");
        Assert.Equal(HttpStatusCode.Forbidden, (await Import(_f.ClientFor(nurse.Token), new[] { Row() })).StatusCode);

        var c = _f.ClientFor(owner.Token);
        Assert.Equal(HttpStatusCode.BadRequest, (await Import(c, Array.Empty<object>())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Import(c, Enumerable.Range(0, 1001).Select(i => Row(first: $"P{i}")).ToArray())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _f.CreateClient().PostAsJsonAsync("/api/patients/import", new { rows = new[] { Row() } })).StatusCode);
    }

    [Theory]
    [InlineData("2000-02-30")]
    [InlineData("1850-01-01")]
    [InlineData("2999-01-01")]
    [InlineData("hoy")]
    public async Task Invalid_birth_dates_are_errors(string dob)
    {
        var owner = await _f.RegisterDoctorAsync($"imp-dob-{Guid.NewGuid():N}@x.com");
        var res = await Json(await Preview(_f.ClientFor(owner.Token), Row(dob: dob)));
        Assert.Equal(1, res.GetProperty("errors").GetInt32());
    }
}
