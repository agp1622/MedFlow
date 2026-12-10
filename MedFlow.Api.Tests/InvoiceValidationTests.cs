using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace MedFlow.Api.Tests;

/// <summary>Issue #77: invoice amount and due date limits.</summary>
public class InvoiceValidationTests : IClassFixture<TestApiFactory>
{
    private readonly TestApiFactory _f;
    public InvoiceValidationTests(TestApiFactory f) => _f = f;

    private async Task<(string Token, int PatientId)> SetupAsync(string tag)
    {
        var doc = await _f.RegisterDoctorAsync($"inv-{tag}@x.com");
        return (doc.Token, await _f.CreatePatientAsync(doc.Token, $"inv-p-{tag}@x.com"));
    }

    private static object Body(int pid, decimal amount, DateTime? due = null) => new
    {
        patientId = pid, serviceDescription = "Consultation", amount, dueDate = due
    };

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("0.001")]
    [InlineData("1000000.01")]
    [InlineData("12.345")]
    public async Task Create_rejects_invalid_amounts(string amount)
    {
        var (token, pid) = await SetupAsync("a" + amount.Replace(".", "d").Replace("-", "m"));
        var res = await _f.ClientFor(token).PostAsJsonAsync("/api/invoices", Body(pid, decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(json.GetProperty("errors").TryGetProperty("amount", out _));
    }

    [Theory]
    [InlineData("0.01")]
    [InlineData("1000000.00")]
    [InlineData("150.5")]
    public async Task Create_accepts_amounts_in_range(string amount)
    {
        var (token, pid) = await SetupAsync("ok" + amount.Replace(".", "d"));
        var res = await _f.ClientFor(token).PostAsJsonAsync("/api/invoices", Body(pid, decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
    }

    [Fact]
    public async Task Create_rejects_a_due_date_in_the_past_but_allows_today_and_none()
    {
        var (token, pid) = await SetupAsync("due");
        var c = _f.ClientFor(token);
        var past = await c.PostAsJsonAsync("/api/invoices", Body(pid, 10m, DateTime.UtcNow.AddDays(-10)));
        Assert.Equal(HttpStatusCode.BadRequest, past.StatusCode);
        Assert.True((await past.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty("dueDate", out _));
        Assert.Equal(HttpStatusCode.Created, (await c.PostAsJsonAsync("/api/invoices", Body(pid, 10m, DateTime.UtcNow.Date))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await c.PostAsJsonAsync("/api/invoices", Body(pid, 10m, null))).StatusCode);
    }

    [Fact]
    public async Task Message_is_localized_in_spanish()
    {
        var (token, pid) = await SetupAsync("es");
        var c = _f.ClientFor(token);
        c.DefaultRequestHeaders.Add("Accept-Language", "es");
        var res = await c.PostAsJsonAsync("/api/invoices", Body(pid, 0m));
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("importe", json.GetProperty("errors").GetProperty("amount")[0].GetString());
    }

    [Fact]
    public async Task Update_checks_a_changed_amount_and_due_date_only()
    {
        var (token, pid) = await SetupAsync("upd");
        var c = _f.ClientFor(token);
        var due = DateTime.UtcNow.Date.AddDays(5);
        var created = await (await c.PostAsJsonAsync("/api/invoices", Body(pid, 100m, due))).Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetInt32();

        object Put(decimal amount, DateTime? d, string status = "Pending") => new
        {
            serviceDescription = "Consultation", amount, status, dueDate = d, paidAmount = (decimal?)null, notes = "n"
        };

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync($"/api/invoices/{id}", Put(-1m, due))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync($"/api/invoices/{id}", Put(100m, DateTime.UtcNow.AddDays(-30)))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PutAsJsonAsync($"/api/invoices/{id}", Put(100m, due, "Cancelled"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PutAsJsonAsync($"/api/invoices/{id}", Put(250m, due))).StatusCode);
    }
}
