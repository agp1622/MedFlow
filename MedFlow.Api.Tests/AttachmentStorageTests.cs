using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MedFlow.Core.Entities;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedFlow.Api.Tests;

/// <summary>Issue #81: attachment files live outside wwwroot and are never served as static files.</summary>
public class AttachmentStorageTests : IClassFixture<TestApiFactory>
{
    private readonly TestApiFactory _f;
    public AttachmentStorageTests(TestApiFactory f) => _f = f;

    private async Task<(string Token, int PatientId, int AttachmentId, string StoredName)> UploadAsync(string tag)
    {
        var doc = await _f.RegisterDoctorAsync($"stor-{tag}@x.com");
        var pid = await _f.CreatePatientAsync(doc.Token, $"stor-p-{tag}@x.com");
        var form = new MultipartFormDataContent { { new StringContent(pid.ToString()), "patientId" } };
        var file = new ByteArrayContent(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        file.Headers.ContentType = new("image/png");
        form.Add(file, "file", "x.png");
        var res = await _f.ClientFor(doc.Token).PostAsync("/api/attachments", form);
        res.EnsureSuccessStatusCode();
        var id = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        var stored = await _f.WithDbAsync(async db => (await db.PatientAttachments.IgnoreQueryFilters().FirstAsync(a => a.Id == id)).StoredFileName);
        return (doc.Token, pid, id, stored);
    }

    private string ContentRoot => _f.Services.GetRequiredService<IWebHostEnvironment>().ContentRootPath;

    [Fact]
    public async Task Uploads_are_stored_outside_wwwroot_and_not_served_statically()
    {
        var (token, pid, id, stored) = await UploadAsync("new");

        Assert.True(File.Exists(Path.Combine(TestApiFactory.UploadsRoot, pid.ToString(), stored)));
        Assert.False(File.Exists(Path.Combine(ContentRoot, "wwwroot", "uploads", "attachments", pid.ToString(), stored)));

        var anon = _f.ClientFor();
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync($"/uploads/attachments/{pid}/{stored}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _f.ClientFor(token).GetAsync($"/api/attachments/{id}/download")).StatusCode);
    }

    [Fact]
    public async Task Legacy_files_under_wwwroot_are_still_served_through_the_api_but_not_statically()
    {
        var (token, pid, id, stored) = await UploadAsync("legacy");
        var legacyDir = Path.Combine(ContentRoot, "wwwroot", "uploads", "attachments", pid.ToString());
        var legacyPath = Path.Combine(legacyDir, stored);
        var newPath = Path.Combine(TestApiFactory.UploadsRoot, pid.ToString(), stored);
        Directory.CreateDirectory(legacyDir);
        File.Move(newPath, legacyPath);
        try
        {
            Assert.Equal(HttpStatusCode.OK, (await _f.ClientFor(token).GetAsync($"/api/attachments/{id}/download")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await _f.ClientFor().GetAsync($"/uploads/attachments/{pid}/{stored}")).StatusCode);

            // Deleting removes it from wherever it is
            Assert.Equal(HttpStatusCode.NoContent, (await _f.ClientFor(token).DeleteAsync($"/api/attachments/{id}")).StatusCode);
            Assert.False(File.Exists(legacyPath));
        }
        finally
        {
            if (File.Exists(legacyPath)) File.Delete(legacyPath);
            if (Directory.Exists(legacyDir) && !Directory.EnumerateFileSystemEntries(legacyDir).Any()) Directory.Delete(legacyDir);
        }
    }

    [Fact]
    public async Task Missing_file_returns_the_localized_not_found()
    {
        var (token, pid, id, stored) = await UploadAsync("missing");
        File.Delete(Path.Combine(TestApiFactory.UploadsRoot, pid.ToString(), stored));
        Assert.Equal(HttpStatusCode.NotFound, (await _f.ClientFor(token).GetAsync($"/api/attachments/{id}/download")).StatusCode);
    }
}
