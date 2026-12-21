using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace MedFlow.Api.Tests;

/// <summary>Issue #14: secure, per-patient message thread between a patient and the care team.</summary>
public class MessagingTests : IClassFixture<TestApiFactory>
{
    private readonly TestApiFactory _f;
    public MessagingTests(TestApiFactory f) => _f = f;

    private static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0 };
    private static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    private static MultipartFormDataContent Form(string? body, byte[]? file = null, string type = "image/png", string name = "photo.png")
    {
        var c = new MultipartFormDataContent();
        if (body != null) c.Add(new StringContent(body), "body");
        if (file != null)
        {
            var f = new ByteArrayContent(file);
            f.Headers.ContentType = new MediaTypeHeaderValue(type);
            c.Add(f, "file", name);
        }
        return c;
    }

    private async Task<(AuthResult Doctor, int PatientId, AuthResult Patient)> WorldAsync(string tag)
    {
        var doctor = await _f.RegisterDoctorAsync($"msg-doc-{tag}@x.com");
        var pid = await _f.CreatePatientAsync(doctor.Token, $"msg-pat-{tag}@x.com");
        var patient = await _f.OnboardPatientAsync(doctor.Token, pid, $"msg-pat-{tag}@x.com");
        return (doctor, pid, patient);
    }

    [Fact]
    public async Task Patient_and_clinic_can_exchange_messages_in_order()
    {
        var w = await WorldAsync("flow");
        var p = _f.ClientFor(w.Patient.Token); var d = _f.ClientFor(w.Doctor.Token);

        Assert.Equal(HttpStatusCode.OK, (await p.PostAsync("/api/portal/messages", Form("Hello doctor"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await d.PostAsync($"/api/messages/patient/{w.PatientId}", Form("Hello patient"))).StatusCode);

        var forPatient = await Json(await p.GetAsync("/api/portal/messages"));
        var forStaff = await Json(await d.GetAsync($"/api/messages/patient/{w.PatientId}"));
        Assert.Equal(2, forPatient.GetArrayLength());
        Assert.Equal("Hello doctor", forPatient[0].GetProperty("body").GetString());
        Assert.True(forPatient[0].GetProperty("fromPatient").GetBoolean());
        Assert.Equal("Hello patient", forStaff[1].GetProperty("body").GetString());
        Assert.False(forStaff[1].GetProperty("fromPatient").GetBoolean());
    }

    [Fact]
    public async Task Unread_counts_go_down_when_the_other_side_reads()
    {
        var w = await WorldAsync("unread");
        var p = _f.ClientFor(w.Patient.Token); var d = _f.ClientFor(w.Doctor.Token);
        await p.PostAsync("/api/portal/messages", Form("one"));
        await p.PostAsync("/api/portal/messages", Form("two"));

        Assert.Equal(2, (await Json(await d.GetAsync("/api/messages/unread-count"))).GetProperty("unread").GetInt32());
        var threads = await Json(await d.GetAsync("/api/messages/threads"));
        Assert.Equal(2, threads[0].GetProperty("unreadCount").GetInt32());

        Assert.Equal(HttpStatusCode.NoContent, (await d.PostAsync($"/api/messages/patient/{w.PatientId}/read", null)).StatusCode);
        Assert.Equal(0, (await Json(await d.GetAsync("/api/messages/unread-count"))).GetProperty("unread").GetInt32());

        await d.PostAsync($"/api/messages/patient/{w.PatientId}", Form("reply"));
        Assert.Equal(1, (await Json(await p.GetAsync("/api/portal/messages/unread-count"))).GetProperty("unread").GetInt32());
        await p.PostAsync("/api/portal/messages/read", null);
        Assert.Equal(0, (await Json(await p.GetAsync("/api/portal/messages/unread-count"))).GetProperty("unread").GetInt32());
    }

    [Fact]
    public async Task An_attachment_uses_the_existing_pipeline_and_downloads_for_both_sides()
    {
        var w = await WorldAsync("file");
        var p = _f.ClientFor(w.Patient.Token); var d = _f.ClientFor(w.Doctor.Token);
        var sent = await Json(await p.PostAsync("/api/portal/messages", Form("see photo", Png)));
        var id = sent.GetProperty("attachment").GetProperty("id").GetInt32();

        var asStaff = await d.GetAsync($"/api/attachments/{id}/download");
        Assert.Equal(HttpStatusCode.OK, asStaff.StatusCode);
        Assert.Equal(Png, await asStaff.Content.ReadAsByteArrayAsync());
        var asPatient = await p.GetAsync($"/api/portal/attachments/{id}/download");
        Assert.Equal(HttpStatusCode.OK, asPatient.StatusCode);

        // It also shows up in the chart's attachments
        var list = await Json(await d.GetAsync($"/api/attachments/patient/{w.PatientId}"));
        Assert.Contains(list.EnumerateArray(), a => a.GetProperty("category").GetString() == "Message");
    }

    [Fact]
    public async Task Staff_can_attach_a_file_to_a_reply()
    {
        var w = await WorldAsync("staff-file");
        var res = await _f.ClientFor(w.Doctor.Token).PostAsync($"/api/messages/patient/{w.PatientId}",
            Form(null, Encoding.ASCII.GetBytes("%PDF-1.4 test"), "application/pdf", "result.pdf"));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var att = (await Json(res)).GetProperty("attachment");
        Assert.Equal("result.pdf", att.GetProperty("fileName").GetString());
        Assert.Equal(HttpStatusCode.OK, (await _f.ClientFor(w.Patient.Token).GetAsync($"/api/portal/attachments/{att.GetProperty("id").GetInt32()}/download")).StatusCode);
    }

    [Theory]
    [InlineData("html")]
    [InlineData("svg")]
    [InlineData("mismatch")]
    [InlineData("large")]
    [InlineData("empty")]
    [InlineData("toolong")]
    public async Task Invalid_messages_are_rejected(string kind)
    {
        var w = await WorldAsync($"bad-{kind}");
        var p = _f.ClientFor(w.Patient.Token);
        var content = kind switch
        {
            "html" => Form("x", Encoding.UTF8.GetBytes("<html><script>1</script></html>"), "image/png"),
            "svg" => Form("x", Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg'/>"), "image/svg+xml", "a.svg"),
            "mismatch" => Form("x", Png, "application/pdf", "a.pdf"),
            "large" => Form("x", new byte[11 * 1024 * 1024].Select((_, i) => i < 8 ? Png[i] : (byte)0).ToArray()),
            "empty" => Form("   "),
            _ => Form(new string('a', 4001)),
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await p.PostAsync("/api/portal/messages", content)).StatusCode);
    }

    [Fact]
    public async Task A_patient_only_ever_reaches_their_own_thread()
    {
        var a = await WorldAsync("iso-a");
        var b = await WorldAsync("iso-b");
        await _f.ClientFor(a.Patient.Token).PostAsync("/api/portal/messages", Form("secret of A"));
        var seenByB = await Json(await _f.ClientFor(b.Patient.Token).GetAsync("/api/portal/messages"));
        Assert.Equal(0, seenByB.GetArrayLength());
        // A different clinic's doctor cannot read or write A's thread
        var other = _f.ClientFor(b.Doctor.Token);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/messages/patient/{a.PatientId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/api/messages/patient/{a.PatientId}", Form("hi"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/api/messages/patient/{a.PatientId}/read", null)).StatusCode);
        Assert.Equal(0, (await Json(await other.GetAsync("/api/messages/threads"))).GetArrayLength());
        Assert.Equal(0, (await Json(await other.GetAsync("/api/messages/unread-count"))).GetProperty("unread").GetInt32());
    }

    [Fact]
    public async Task Patients_cannot_use_the_staff_endpoints_and_staff_cannot_use_the_portal_ones()
    {
        var w = await WorldAsync("roles");
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.ClientFor(w.Patient.Token).GetAsync("/api/messages/threads")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.ClientFor(w.Doctor.Token).GetAsync("/api/portal/messages")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _f.CreateClient().GetAsync("/api/portal/messages")).StatusCode);
    }

    [Fact]
    public async Task A_receptionist_cannot_read_messages()
    {
        var w = await WorldAsync("recep");
        var rec = await _f.JoinStaffAsync(w.Doctor.Token, "msg-recep@x.com", "Receptionist");
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.ClientFor(rec.Token).GetAsync($"/api/messages/patient/{w.PatientId}")).StatusCode);
    }

    [Fact]
    public async Task Cannot_message_a_patient_without_portal_access()
    {
        var doc = await _f.RegisterDoctorAsync("msg-noportal@x.com");
        var pid = await _f.CreatePatientAsync(doc.Token, "msg-noportal-pat@x.com");
        var res = await _f.ClientFor(doc.Token).PostAsync($"/api/messages/patient/{pid}", Form("hello"));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task The_patient_gets_one_email_for_a_burst_and_it_never_contains_the_message()
    {
        var w = await WorldAsync("mail");
        var d = _f.ClientFor(w.Doctor.Token);
        var to = "msg-pat-mail@x.com";
        var before = _f.Email.Sent.Count(m => m.To == to);
        await d.PostAsync($"/api/messages/patient/{w.PatientId}", Form("private lab result details"));
        await d.PostAsync($"/api/messages/patient/{w.PatientId}", Form("second private message"));
        var mails = _f.Email.Sent.Where(m => m.To == to).Skip(before).ToList();
        Assert.Single(mails);
        Assert.DoesNotContain("private", mails[0].Body);

        // After the patient reads, the next reply notifies again
        await _f.ClientFor(w.Patient.Token).PostAsync("/api/portal/messages/read", null);
        await d.PostAsync($"/api/messages/patient/{w.PatientId}", Form("third"));
        Assert.Equal(2, _f.Email.Sent.Count(m => m.To == to) - before);
    }

    [Fact]
    public async Task Reads_and_writes_are_audited()
    {
        var w = await WorldAsync("audit");
        await _f.ClientFor(w.Patient.Token).PostAsync("/api/portal/messages", Form("hi"));
        await _f.ClientFor(w.Doctor.Token).GetAsync($"/api/messages/patient/{w.PatientId}");
        var log = await Json(await _f.ClientFor(w.Doctor.Token).GetAsync($"/api/patients/{w.PatientId}/audit-log?pageSize=50"));
        var kinds = log.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("itemKind").GetString()).ToList();
        Assert.Contains("Message", kinds);
    }

    [Fact]
    public async Task Sending_is_rate_limited_per_user()
    {
        await using var limited = new TestApiFactory().WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { ["RateLimiting:MessagesPermitLimit"] = "2" })));
        var client = limited.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/register", new { email = "msg-rl@x.com", password = TestApiFactory.Password, firstName = "A", lastName = "B", specialty = "GP" });
        var token = (await Json(login)).GetProperty("token").GetString()!;
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            statuses.Add((await client.PostAsync("/api/messages/patient/1", Form("x"))).StatusCode);
        }
        Assert.Contains(HttpStatusCode.TooManyRequests, statuses);
    }
}
