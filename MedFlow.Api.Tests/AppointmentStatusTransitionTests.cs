using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MedFlow.Api.Controllers;
using MedFlow.Core.Enums;

namespace MedFlow.Api.Tests;

/// <summary>Issue #85: appointment status follows a sensible state machine.</summary>
public class AppointmentStatusTransitionTests : IClassFixture<TestApiFactory>
{
    private readonly TestApiFactory _f;
    public AppointmentStatusTransitionTests(TestApiFactory f) => _f = f;

    [Theory]
    [InlineData(AppointmentStatus.Pending, AppointmentStatus.Confirmed, true)]
    [InlineData(AppointmentStatus.Pending, AppointmentStatus.Completed, true)]
    [InlineData(AppointmentStatus.Pending, AppointmentStatus.NoShow, true)]
    [InlineData(AppointmentStatus.Pending, AppointmentStatus.Cancelled, true)]
    [InlineData(AppointmentStatus.Confirmed, AppointmentStatus.Pending, false)]
    [InlineData(AppointmentStatus.Confirmed, AppointmentStatus.Completed, true)]
    [InlineData(AppointmentStatus.Confirmed, AppointmentStatus.NoShow, true)]
    [InlineData(AppointmentStatus.Confirmed, AppointmentStatus.Cancelled, true)]
    [InlineData(AppointmentStatus.Completed, AppointmentStatus.Pending, false)]
    [InlineData(AppointmentStatus.Completed, AppointmentStatus.Cancelled, false)]
    [InlineData(AppointmentStatus.Completed, AppointmentStatus.NoShow, true)]
    [InlineData(AppointmentStatus.NoShow, AppointmentStatus.Completed, true)]
    [InlineData(AppointmentStatus.NoShow, AppointmentStatus.Confirmed, false)]
    [InlineData(AppointmentStatus.Cancelled, AppointmentStatus.Completed, false)]
    [InlineData(AppointmentStatus.Cancelled, AppointmentStatus.Confirmed, false)]
    [InlineData(AppointmentStatus.Cancelled, AppointmentStatus.Pending, false)]
    [InlineData(AppointmentStatus.Cancelled, AppointmentStatus.Cancelled, true)]
    public void Transition_table(AppointmentStatus from, AppointmentStatus to, bool allowed) =>
        Assert.Equal(allowed, AppointmentsController.CanTransition(from, to));

    private async Task<(HttpClient Client, int Id)> BookedAsync(string tag)
    {
        var doc = await _f.RegisterDoctorAsync($"st-{tag}@x.com");
        var pid = await _f.CreatePatientAsync(doc.Token, $"st-p-{tag}@x.com");
        var c = _f.ClientFor(doc.Token);
        var res = await c.PostAsJsonAsync("/api/appointments", new
        {
            patientId = pid, scheduledAt = DateTime.UtcNow.AddDays(3), durationMinutes = 30, type = "FollowUp"
        });
        res.EnsureSuccessStatusCode();
        return (c, (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32());
    }

    private static Task<HttpResponseMessage> Patch(HttpClient c, int id, string status) =>
        c.PatchAsJsonAsync($"/api/appointments/{id}/status", status);

    [Fact]
    public async Task A_cancelled_appointment_cannot_be_completed_or_reconfirmed()
    {
        var (c, id) = await BookedAsync("cancel");
        Assert.Equal(HttpStatusCode.NoContent, (await Patch(c, id, "Cancelled")).StatusCode);
        var res = await Patch(c, id, "Completed");
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.True((await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty("status", out _));
        Assert.Equal(HttpStatusCode.BadRequest, (await Patch(c, id, "Confirmed")).StatusCode);
    }

    [Fact]
    public async Task Staff_can_complete_a_confirmed_visit_and_not_send_it_back_to_pending()
    {
        var (c, id) = await BookedAsync("complete");
        Assert.Equal(HttpStatusCode.NoContent, (await Patch(c, id, "Confirmed")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Patch(c, id, "Completed")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Patch(c, id, "Pending")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Patch(c, id, "NoShow")).StatusCode); // correction
    }

    [Fact]
    public async Task Update_endpoint_follows_the_same_rules()
    {
        var (c, id) = await BookedAsync("put");
        Assert.Equal(HttpStatusCode.NoContent, (await Patch(c, id, "Cancelled")).StatusCode);
        var res = await c.PutAsJsonAsync($"/api/appointments/{id}", new
        {
            scheduledAt = DateTime.UtcNow.AddDays(3), durationMinutes = 30, type = "FollowUp", status = "Completed"
        });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Message_is_localized_in_spanish()
    {
        var (c, id) = await BookedAsync("es");
        await Patch(c, id, "Cancelled");
        c.DefaultRequestHeaders.Add("Accept-Language", "es");
        var res = await Patch(c, id, "Completed");
        var msg = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty("status")[0].GetString();
        Assert.Contains("No se puede cambiar", msg);
    }
}
