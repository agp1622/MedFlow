using MedFlow.Core;
using MedFlow.Api.Authorization;
using MedFlow.Api.Extensions;
using MedFlow.Api.Localization;
using MedFlow.Core.DTOs;
using MedFlow.Core.Entities;
using MedFlow.Core.Enums;
using MedFlow.Core.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedFlow.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[HasPermission(Permission.ClinicRead)]
public class AppointmentsController : ControllerBase
{
    private readonly IAppointmentRepository _appointments;
    private readonly IReminderRepository _reminders;
    private readonly IAuditService _audit;
    private readonly IWaitlistService _waitlist;
    private readonly IClinicService _clinics;

    public AppointmentsController(IAppointmentRepository appointments, IReminderRepository reminders, IAuditService audit,
        IWaitlistService waitlist, IClinicService clinics)
    {
        _clinics = clinics;
        _waitlist = waitlist;
        _appointments = appointments;
        _reminders = reminders;
        _audit = audit;
    }

    /// <summary>Start of the slot this appointment frees if it is cancelled or deleted now; null if it holds none.</summary>
    private static DateTime? FreedSlot(Appointment appt) =>
        appt.Status != AppointmentStatus.Cancelled && appt.ScheduledAt > DateTime.UtcNow ? appt.ScheduledAt : null;

    [HttpGet]
    [HasPermission(Permission.AppointmentsRead)]
    public async Task<ActionResult<PagedResult<AppointmentDto>>> GetAll([FromQuery] QueryParams q)
        => Ok(await _appointments.GetPagedAsync(this.GetScope(), q));

    [HttpGet("today")]
    [HasPermission(Permission.AppointmentsRead)]
    public async Task<ActionResult<IEnumerable<AppointmentDto>>> GetToday()
        => Ok(await _appointments.GetTodayAsync(this.GetScope()));

    [HttpGet("upcoming")]
    [HasPermission(Permission.AppointmentsRead)]
    public async Task<ActionResult<IEnumerable<AppointmentDto>>> GetUpcoming([FromQuery] int count = 5)
        => Ok(await _appointments.GetUpcomingAsync(this.GetScope(), count));

    [HttpGet("patient/{patientId:int}")]
    [HasPermission(Permission.AppointmentsRead)]
    public async Task<ActionResult<IEnumerable<AppointmentDto>>> GetByPatient(int patientId)
    {
        if (!await this.AuditAsync(_audit, patientId, AuditAction.View, AuditItemKind.Appointment, null)) return NotFound();
        return Ok(await _appointments.GetByPatientAsync(patientId, this.GetScope()));
    }

    [HttpGet("{id:int}")]
    [HasPermission(Permission.AppointmentsRead)]
    public async Task<ActionResult<AppointmentDto>> GetById(int id)
    {
        var appt = await _appointments.GetInClinicAsync(id, this.GetScope().ClinicId);
        if (appt == null) return NotFound();
        if (!await this.AuditAsync(_audit, appt.PatientId, AuditAction.View, AuditItemKind.Appointment, appt.Id)) return NotFound();
        return Ok(appt);
    }

    [HttpGet("{id:int}/reminders")]
    [HasPermission(Permission.AppointmentsRead)]
    public async Task<ActionResult<ReminderLogDto>> GetReminders(int id)
    {
        var log = await _reminders.GetLogAsync(id, this.GetScope());
        return log == null ? NotFound() : Ok(log);
    }

    [HttpPost]
    [HasPermission(Permission.AppointmentsWrite)]
    public async Task<ActionResult<AppointmentDto>> Create([FromBody] CreateAppointmentRequest req)
    {
        if (IsInThePast(req.ScheduledAt)) return PastDateResult();
        var scope = this.GetScope();
        // The doctor must belong to the caller's clinic; anything else looks like a missing doctor
        var doctorId = await _clinics.ResolveTreatingDoctorAsync(scope, req.DoctorId);
        if (doctorId == null) return NotFound();
        if (!await this.AuditAsync(_audit, req.PatientId, AuditAction.Change, AuditItemKind.Appointment, null)) return NotFound();
        var appt = new Appointment
        {
            PatientId = req.PatientId,
            DoctorId = doctorId,
            ClinicId = scope.ClinicId,
            ScheduledAt = req.ScheduledAt,
            DurationMinutes = req.DurationMinutes,
            Type = req.Type,
            Status = AppointmentStatus.Pending,
            Reason = req.Reason,
            Location = req.Location
        };
        var created = await _appointments.AddAsync(appt);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    [HasPermission(Permission.AppointmentsWrite)]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateAppointmentRequest req)
    {
        var appt = await _appointments.GetInClinicAsync(id, this.GetScope().ClinicId);
        if (appt == null) return NotFound();

        // Only moving an appointment to a past time is refused; notes and status of a past visit stay editable
        if (req.ScheduledAt != appt.ScheduledAt && IsInThePast(req.ScheduledAt)) return PastDateResult();
        if (!CanTransition(appt.Status, req.Status)) return InvalidTransitionResult(appt.Status, req.Status);

        var before = AuditDiff.Snapshot(appt);
        var freedAt = FreedSlot(appt);
        appt.ScheduledAt = req.ScheduledAt;
        appt.DurationMinutes = req.DurationMinutes;
        appt.Type = req.Type;
        appt.Status = req.Status;
        appt.Reason = req.Reason;
        appt.Notes = req.Notes;
        appt.Location = req.Location;

        // Recording saves the in-memory edit together with the event
        if (!await this.AuditAsync(_audit, appt.PatientId, AuditAction.Change, AuditItemKind.Appointment, appt.Id, AuditDiff.Changed(before, appt))) return NotFound();
        await _appointments.UpdateAsync(appt);
        if (freedAt != null && appt.Status == AppointmentStatus.Cancelled)
            await _waitlist.OfferFreedSlotAsync(appt.DoctorId, freedAt.Value);
        return NoContent();
    }

    [HttpPatch("{id:int}/status")]
    [HasPermission(Permission.AppointmentsWrite)]
    public async Task<IActionResult> UpdateStatus(int id, [FromBody] AppointmentStatus status)
    {
        var appt = await _appointments.GetInClinicAsync(id, this.GetScope().ClinicId);
        if (appt == null) return NotFound();
        if (!CanTransition(appt.Status, status)) return InvalidTransitionResult(appt.Status, status);
        var before = AuditDiff.Snapshot(appt);
        var freedAt = FreedSlot(appt);
        appt.Status = status;
        if (!await this.AuditAsync(_audit, appt.PatientId, AuditAction.Change, AuditItemKind.Appointment, appt.Id, AuditDiff.Changed(before, appt))) return NotFound();
        await _appointments.UpdateAsync(appt);
        if (freedAt != null && status == AppointmentStatus.Cancelled)
            await _waitlist.OfferFreedSlotAsync(appt.DoctorId, freedAt.Value);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    [HasPermission(Permission.AppointmentsWrite)]
    public async Task<IActionResult> Delete(int id)
    {
        var appt = await _appointments.GetInClinicAsync(id, this.GetScope().ClinicId);
        if (appt == null) return NotFound();
        if (!await this.AuditAsync(_audit, appt.PatientId, AuditAction.Change, AuditItemKind.Appointment, id)) return NotFound();
        var freedAt = FreedSlot(appt);
        await _appointments.DeleteAsync(id);
        if (freedAt != null) await _waitlist.OfferFreedSlotAsync(appt.DoctorId, freedAt.Value);
        return NoContent();
    }

    /// <summary>
    /// Appointment times are clinic wall-clock values with no time zone, while the server clock is UTC, so "now" in the
    /// clinic can be up to 12 hours behind UTC. Anything earlier than that is in the past in every time zone.
    /// </summary>
    private static readonly TimeSpan PastTolerance = TimeSpan.FromHours(12);

    private static bool IsInThePast(DateTime scheduledAt) => scheduledAt < DateTime.UtcNow - PastTolerance;

    private BadRequestObjectResult PastDateResult() =>
        BadRequest(new ValidationProblemDetails(new Dictionary<string, string[]> { ["scheduledAt"] = new[] { this.T("Appointment.PastDate") } })
        {
            Status = StatusCodes.Status400BadRequest,
            Title = this.T("Error.Validation"),
            Instance = Request.Path
        });

    /// <summary>
    /// Pending and Confirmed visits can move forward (confirm, complete, cancel, no-show). Completed and NoShow can be
    /// swapped to correct a mistaken click; a Cancelled visit is final (book a new one instead). Same status is a no-op.
    /// </summary>
    public static bool CanTransition(AppointmentStatus from, AppointmentStatus to) => from == to || (from, to) switch
    {
        (AppointmentStatus.Pending, _) => true,
        (AppointmentStatus.Confirmed, AppointmentStatus.Pending) => false,
        (AppointmentStatus.Confirmed, _) => true,
        (AppointmentStatus.Completed, AppointmentStatus.NoShow) => true,
        (AppointmentStatus.NoShow, AppointmentStatus.Completed) => true,
        _ => false
    };

    private BadRequestObjectResult InvalidTransitionResult(AppointmentStatus from, AppointmentStatus to) =>
        BadRequest(new ValidationProblemDetails(new Dictionary<string, string[]> { ["status"] = new[] { this.T("Appointment.InvalidTransition", from.ToString(), to.ToString()) } })
        {
            Status = StatusCodes.Status400BadRequest,
            Title = this.T("Error.Validation"),
            Instance = Request.Path
        });
}
