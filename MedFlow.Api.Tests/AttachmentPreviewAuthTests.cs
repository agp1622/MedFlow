using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace MedFlow.Api.Tests;

/// <summary>Issue #79: the session JWT must never be accepted from the URL query string.</summary>
public class AttachmentPreviewAuthTests : IClassFixture<TestApiFactory>
{
    private readonly TestApiFactory _f;
    public AttachmentPreviewAuthTests(TestApiFactory f) => _f = f;

    private async Task<(string Token, int AttachmentId)> SetupAsync(string tag)
    {
        var doc = await _f.RegisterDoctorAsync($"prev-{tag}@x.com");
        var patientId = await _f.CreatePatientAsync(doc.Token, $"prev-p-{tag}@x.com");
        var form = new MultipartFormDataContent
        {
            { new StringContent(patientId.ToString()), "patientId" }
        };
        var file = new ByteArrayContent(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        file.Headers.ContentType = new("image/png");
        form.Add(file, "file", "x.png");
        var res = await _f.ClientFor(doc.Token).PostAsync("/api/attachments", form);
        res.EnsureSuccessStatusCode();
        var id = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        return (doc.Token, id);
    }

    [Fact]
    public async Task Preview_works_with_the_authorization_header()
    {
        var (token, id) = await SetupAsync("hdr");
        var res = await _f.ClientFor(token).GetAsync($"/api/attachments/{id}/preview");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("image/png", res.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Preview_rejects_a_token_passed_in_the_query_string()
    {
        var (token, id) = await SetupAsync("qs");
        var res = await _f.ClientFor().GetAsync($"/api/attachments/{id}/preview?access_token={token}");
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Other_attachment_endpoints_also_ignore_the_query_string_token()
    {
        var (token, id) = await SetupAsync("qs2");
        var res = await _f.ClientFor().GetAsync($"/api/attachments/{id}/download?access_token={token}");
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }
}
