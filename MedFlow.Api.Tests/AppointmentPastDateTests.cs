using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MedFlow.Core.Entities;
using MedFlow.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Api.Tests;

public class AppointmentPastDateTests : IClassFixture<TestApiFactory>
{
    private readonly TestApiFactory _f;
    public AppointmentPastDateTests(TestApiFactory f) => _f = f;

    private Task<HttpResponseMessage> CreateAsync(string token, int patientId, DateTime at, string? lang = null)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/appointments")
        {
            Content = JsonContent.Create(new { patientId, scheduledAt = at, durationMinutes = 30, type = "FollowUp", reason = "Checkup" })
        };
        if (lang != null) req.Headers.AcceptLanguage.ParseAdd(lang);
        return _f.ClientFor(token).SendAsync(req);
    }

    private async Task<int> SeedPastAppointmentAsync(AuthResult doc, int patientId, DateTime at) =>
        await _f.WithDbAsync(async db =>
        {
            var a = new Appointment { PatientId = patientId, DoctorId = doc.UserId, ScheduledAt = at,
                Type = AppointmentType.FollowUp, Status = AppointmentStatus.Confirmed, DurationMinutes = 30 };
            db.Appointments.Add(a);
            await db.SaveChangesAsync();
            return a.Id;
        });

    private Task<HttpResponseMessage> UpdateAsync(string token, int id, DateTime at, string notes = "n") =>
        _f.ClientFor(token).PutAsJsonAsync($"/api/appointments/{id}", new
        {
            scheduledAt = at, durationMinutes = 30, type = "FollowUp", status = "Confirmed", reason = "r", notes, location = "L"
        });

    [Theory]
    [InlineData(-1)]
    [InlineData(-30)]
    [InlineData(-1825)]
    public async Task Create_rejects_a_time_in_the_past(int daysOffset)
    {
        var doc = await _f.RegisterDoctorAsync($"past-create{daysOffset}@x.com");
        var pid = await _f.CreatePatientAsync(doc.Token, $"p-create{daysOffset}@x.com");
        var res = await CreateAsync(doc.Token, pid, DateTime.UtcNow.AddDays(daysOffset));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(json.GetProperty("errors").TryGetProperty("scheduledAt", out _));
    }

    [Theory]
    [InlineData(-10)]   // slow form entry
    [InlineData(-300)]  // a clinic west of UTC, still earlier today locally
    [InlineData(60)]
    public async Task Create_accepts_now_and_later_including_time_zone_slack(int minutesOffset)
    {
        var doc = await _f.RegisterDoctorAsync($"past-ok{minutesOffset}@x.com");
        var pid = await _f.CreatePatientAsync(doc.Token, $"p-ok{minutesOffset}@x.com");
        var res = await CreateAsync(doc.Token, pid, DateTime.UtcNow.AddMinutes(minutesOffset));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
    }

    [Fact]
    public async Task Rejection_message_follows_the_requested_language()
    {
        var doc = await _f.RegisterDoctorAsync("past-lang@x.com");
        var pid = await _f.CreatePatientAsync(doc.Token, "p-lang@x.com");
        var json = await (await CreateAsync(doc.Token, pid, DateTime.UtcNow.AddDays(-9), "en")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("past", json.GetProperty("errors").GetProperty("scheduledAt")[0].GetString()!);
    }

    [Fact]
    public async Task Rescheduling_to_a_past_time_is_rejected_and_the_appointment_is_unchanged()
    {
        var doc = await _f.RegisterDoctorAsync("past-resched@x.com");
        var pid = await _f.CreatePatientAsync(doc.Token, "p-resched@x.com");
        var original = DateTime.UtcNow.AddDays(3);
        var id = (await (await CreateAsync(doc.Token, pid, original)).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        var res = await UpdateAsync(doc.Token, id, DateTime.UtcNow.AddDays(-20));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var stored = await _f.WithDbAsync(db => db.Appointments.AsNoTracking().FirstAsync(a => a.Id == id));
        Assert.True(Math.Abs((stored.ScheduledAt - original).TotalSeconds) < 5);

        Assert.Equal(HttpStatusCode.NoContent, (await UpdateAsync(doc.Token, id, DateTime.UtcNow.AddDays(4))).StatusCode);
    }

    [Fact]
    public async Task Notes_and_status_of_a_past_visit_can_still_be_updated()
    {
        var doc = await _f.RegisterDoctorAsync("past-visit@x.com");
        var pid = await _f.CreatePatientAsync(doc.Token, "p-visit@x.com");
        var pastTime = DateTime.UtcNow.AddDays(-7);
        var id = await SeedPastAppointmentAsync(doc, pid, pastTime);

        // Same time, new notes: allowed
        Assert.Equal(HttpStatusCode.NoContent, (await UpdateAsync(doc.Token, id, pastTime, "visit went well")).StatusCode);
        // Marking the visit completed: allowed
        var patch = await _f.ClientFor(doc.Token).PatchAsJsonAsync($"/api/appointments/{id}/status", "Completed");
        Assert.Equal(HttpStatusCode.NoContent, patch.StatusCode);
        var stored = await _f.WithDbAsync(db => db.Appointments.AsNoTracking().FirstAsync(a => a.Id == id));
        Assert.Equal(AppointmentStatus.Completed, stored.Status);
        Assert.Equal("visit went well", stored.Notes);
    }
}
