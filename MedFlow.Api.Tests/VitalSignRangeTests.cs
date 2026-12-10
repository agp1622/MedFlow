using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace MedFlow.Api.Tests;

/// <summary>Issue #78: vital sign readings must be plausible.</summary>
public class VitalSignRangeTests : IClassFixture<TestApiFactory>
{
    private readonly TestApiFactory _f;
    public VitalSignRangeTests(TestApiFactory f) => _f = f;

    private async Task<(HttpClient Client, int PatientId)> SetupAsync(string tag)
    {
        var doc = await _f.RegisterDoctorAsync($"vr-{tag}@x.com");
        return (_f.ClientFor(doc.Token), await _f.CreatePatientAsync(doc.Token, $"vr-p-{tag}@x.com"));
    }

    [Theory]
    [InlineData("heartRate", 19)]
    [InlineData("heartRate", 301)]
    [InlineData("heartRate", -50)]
    [InlineData("oxygenSaturation", 49)]
    [InlineData("oxygenSaturation", 101)]
    [InlineData("temperature", 29.9)]
    [InlineData("temperature", 45.1)]
    [InlineData("temperature", 1000)]
    [InlineData("height", 19)]
    [InlineData("height", 251)]
    [InlineData("weight", 0.5)]
    [InlineData("weight", 501)]
    [InlineData("weight", -3)]
    public async Task Rejects_out_of_range_readings(string field, double value)
    {
        var (c, pid) = await SetupAsync($"bad-{field}-{value}".Replace(".", "d").Replace("-", "m"));
        var body = new Dictionary<string, object> { ["patientId"] = pid, [field] = value };
        if (field is "heartRate" or "oxygenSaturation") body[field] = (int)value;
        var res = await c.PostAsJsonAsync("/api/vitalsigns", body);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(json.GetProperty("errors").TryGetProperty(field, out _));
    }

    [Fact]
    public async Task Accepts_boundary_and_typical_values()
    {
        var (c, pid) = await SetupAsync("ok");
        foreach (var body in new object[]
        {
            new { patientId = pid, heartRate = 20, oxygenSaturation = 50, temperature = 30m, height = 20m, weight = 1m },
            new { patientId = pid, heartRate = 300, oxygenSaturation = 100, temperature = 45m, height = 250m, weight = 500m },
            new { patientId = pid, bloodPressure = "120/80", heartRate = 72, oxygenSaturation = 98, temperature = 36.6m, height = 175m, weight = 70m },
            new { patientId = pid },
        })
            Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/vitalsigns", body)).StatusCode);
    }

    [Fact]
    public async Task Message_is_localized_and_reports_every_bad_field()
    {
        var (c, pid) = await SetupAsync("es");
        c.DefaultRequestHeaders.Add("Accept-Language", "es");
        var res = await c.PostAsJsonAsync("/api/vitalsigns", new { patientId = pid, heartRate = 5000, weight = -1m });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var errors = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        Assert.Contains("entre 20 y 300", errors.GetProperty("heartRate")[0].GetString());
        Assert.True(errors.TryGetProperty("weight", out _));
    }
}
