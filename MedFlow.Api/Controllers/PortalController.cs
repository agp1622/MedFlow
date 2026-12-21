using MedFlow.Api.Localization;
using MedFlow.Api.Extensions;
using MedFlow.Api.Services;
using MedFlow.Core;
using MedFlow.Core.DTOs;
using MedFlow.Core.Entities;
using MedFlow.Core.Enums;
using MedFlow.Core.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedFlow.Api.Controllers;

/// <summary>
/// Patient portal (read-only except online booking). The patient is ALWAYS resolved from the authenticated user,
/// never from a client-supplied id, so a patient can only ever reach their own records.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = Roles.Patient)]
public class PortalController : ControllerBase
{
    private readonly IPortalRepository _portal;
    private readonly IBookingRepository _booking;
    private readonly IWaitlistRepository _waitlist;
    private readonly IAttachmentStorage _storage;
    private readonly IAuditService _audit;
    private readonly BookingConfirmationService _confirmation;
    private readonly IPaymentGateway _payments;
    private readonly IConfiguration _config;
    private readonly ILogger<PortalController> _logger;
    private readonly IMessagingService _messages;

    public PortalController(IPortalRepository portal, IBookingRepository booking, IWaitlistRepository waitlist, IAttachmentStorage storage, IAuditService audit,
        BookingConfirmationService confirmation, IPaymentGateway payments, IConfiguration config, ILogger<PortalController> logger, IMessagingService messages)
    {
        _messages = messages;
        _confirmation = confirmation;
        _portal = portal;
        _booking = booking;
        _waitlist = waitlist;
        _storage = storage;
        _audit = audit;
        _payments = payments;
        _config = config;
        _logger = logger;
    }

    /// <summary>Records the patient's own view before any data is returned (fail closed).</summary>
    private Task<bool> AuditViewAsync(Patient patient, AuditItemKind kind, int? itemId = null) =>
        this.AuditAsync(_audit, patient.Id, AuditAction.View, kind, itemId);

    private async Task<Patient?> ResolvePatientAsync()
    {
        var patient = await _portal.GetPatientByUserIdAsync(User.GetUserId());
        return patient is { Status: PatientStatus.Active } ? patient : null;
    }

    private ObjectResult Unavailable() =>
        StatusCode(StatusCodes.Status403Forbidden, new { error = this.T("Portal.Unavailable") });

    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        var patient = await ResolvePatientAsync();
        if (patient == null) return Unavailable();
        if (!await AuditViewAsync(patient, AuditItemKind.Patient, patient.Id)) return Unavailable();
        return Ok(await _portal.GetProfileAsync(patient));
    }

    [HttpGet("appointments")]
    public async Task<IActionResult> Appointments()
    {
        var patient = await ResolvePatientAsync();
        if (patient == null) return Unavailable();
        if (!await AuditViewAsync(patient, AuditItemKind.Appointment)) return Unavailable();
        return Ok(await _portal.GetAppointmentsAsync(patient.Id));
    }

    [HttpGet("prescriptions")]
    public async Task<IActionResult> Prescriptions()
    {
        var patient = await ResolvePatientAsync();
        if (patient == null) return Unavailable();
        if (!await AuditViewAsync(patient, AuditItemKind.Prescription)) return Unavailable();
        return Ok(await _portal.GetPrescriptionsAsync(patient.Id));
    }

    [HttpGet("invoices")]
    public async Task<IActionResult> Invoices()
    {
        var patient = await ResolvePatientAsync();
        if (patient == null) return Unavailable();
        if (!await AuditViewAsync(patient, AuditItemKind.Invoice)) return Unavailable();
        return Ok(await _portal.GetInvoicesAsync(patient.Id));
    }

    /// <summary>Starts an online payment for one of the patient's own unpaid invoices.</summary>
    [HttpPost("invoices/{id:int}/checkout")]
    public async Task<IActionResult> Checkout(int id)
    {
        var patient = await ResolvePatientAsync();
        if (patient == null) return Unavailable();

        // Missing and someone-else's look identical: 404
        var invoice = await _portal.GetOwnInvoiceAsync(id, patient.Id);
        if (invoice == null) return NotFound();
        if (invoice.Status is not (InvoiceStatus.Pending or InvoiceStatus.Overdue))
            return BadRequest(new { error = "This invoice is not payable." });
        if (invoice.Amount <= 0) return BadRequest(new { error = "This invoice is not payable." });
        if (!_payments.IsConfigured)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "Online payment is not available right now." });

        var frontendUrl = (_config.GetSection("AllowedOrigins").Get<string[]>()?.FirstOrDefault()
            ?? "http://localhost:5173").TrimEnd('/');
        try
        {
            var url = await _payments.CreateCheckoutSessionAsync(new CheckoutRequest(
                invoice.Id, invoice.InvoiceNumber, invoice.ServiceDescription, invoice.Amount, patient.Email,
                $"{frontendUrl}/portal?payment=success", $"{frontendUrl}/portal?payment=cancelled"));
            return Ok(new { url });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not start checkout for invoice {InvoiceId}", id);
            return StatusCode(StatusCodes.Status502BadGateway, new { error = "Could not start the payment. Please try again." });
        }
    }

    // ── Secure messages with the care team ──────────────────────────────────────
    [HttpGet("messages")]
    public async Task<IActionResult> Messages()
    {
        var patient = await ResolvePatientAsync();
        if (patient == null) return Unavailable();
        if (!await AuditViewAsync(patient, AuditItemKind.Message)) return Unavailable();
        return Ok(await _messages.ListAsync(patient.ClinicId, patient.Id));
    }

    [HttpGet("messages/unread-count")]
    public async Task<IActionResult> UnreadMessages()
    {
        var patient = await ResolvePatientAsync();
        if (patient == null) return Unavailable();
        return Ok(new UnreadMessagesDto(await _messages.UnreadForPatientAsync(patient.ClinicId, patient.Id)));
    }

    /// <summary>Marks what the care team wrote as read.</summary>
    [HttpPost("messages/read")]
    public async Task<IActionResult> MarkMessagesRead()
    {
        var patient = await ResolvePatientAsync();
        if (patient == null) return Unavailable();
        await _messages.MarkReadAsync(patient.ClinicId, patient.Id, readerIsPatient: true);
        return NoContent();
    }

    /// <summary>Sends a message, optionally with one image or PDF. The thread is always the caller's own.</summary>
    [HttpPost("messages")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("messages")]
    [RequestSizeLimit(MessagingService.MaxFileBytes + 64 * 1024)]
    public async Task<IActionResult> SendMessage([FromForm] string? body, IFormFile? file)
    {
        var patient = await ResolvePatientAsync();
        if (patient == null) return Unavailable();
        if (!await this.AuditAsync(_audit, patient.Id, AuditAction.Change, AuditItemKind.Message)) return Unavailable();
        var result = await _messages.SendAsync(patient, fromPatient: true, User.GetUserId(), patient.FullName, body, file);
        if (result.Outcome != SendOutcome.Sent)
            return BadRequest(new { errors = new[] { this.T(MessagesController.KeyFor(result.Outcome)) } });
        return Ok(result.Message);
    }

    [HttpGet("attachments")]
    public async Task<IActionResult> Attachments()
    {
        var patient = await ResolvePatientAsync();
        if (patient == null) return Unavailable();
        if (!await AuditViewAsync(patient, AuditItemKind.Attachment)) return Unavailable();
        return Ok(await _portal.GetSharedAttachmentsAsync(patient.Id));
    }

    [HttpGet("attachments/{id:int}/download")]
    public async Task<IActionResult> Download(int id)
    {
        var patient = await ResolvePatientAsync();
        if (patient == null) return Unavailable();

        // Missing, unshared and someone-else's all look identical: 404
        var attachment = await _portal.GetSharedAttachmentAsync(id, patient.Id);
        if (attachment == null) return NotFound();

        var filePath = _storage.Find(attachment.PatientId, attachment.StoredFileName);
        if (filePath == null) return NotFound();

        if (!await AuditViewAsync(patient, AuditItemKind.Attachment, id)) return Unavailable();
        await _portal.LogAccessAsync(patient.Id, "Attachment", new[] { id }, "Download");
        var bytes = await System.IO.File.ReadAllBytesAsync(filePath);
        return File(bytes, attachment.ContentType, attachment.FileName);
    }

    [HttpGet("notes")]
    public async Task<IActionResult> Notes()
    {
        var patient = await ResolvePatientAsync();
        if (patient == null) return Unavailable();
        if (!await AuditViewAsync(patient, AuditItemKind.Note)) return Unavailable();
        var notes = (await _portal.GetSharedNotesAsync(patient.Id)).ToList();
        if (notes.Count > 0)
            await _portal.LogAccessAsync(patient.Id, "Note", notes.Select(n => n.Id), "View");
        return Ok(notes);
    }

    [HttpGet("booking/slots")]
    public async Task<IActionResult> Slots([FromQuery] DateOnly from, [FromQuery] DateOnly to)
    {
        var patient = await ResolvePatientAsync();
        if (patient == null) return Unavailable();
        if (to < from || to.DayNumber - from.DayNumber > 30)
            return BadRequest(new { error = this.T("Portal.RangeMax") });
        return Ok(await _booking.GetOpenSlotsAsync(patient, from, to));
    }

    [HttpPost("booking")]
    public async Task<IActionResult> Book([FromBody] BookAppointmentRequest req)
    {
        var patient = await ResolvePatientAsync();
        if (patient == null) return Unavailable();
        var reason = string.IsNullOrWhiteSpace(req.Reason) ? null : req.Reason.Trim();
        if (reason is { Length: > 500 })
            return BadRequest(new { error = this.T("Error.ReasonMax", 500) });

        var (outcome, appt) = await _booking.BookAsync(patient, req.StartsAt, reason);
        if (outcome == BookingOutcome.Booked && appt != null)
            await _confirmation.SendAsync(patient, appt); // never throws; the booking is already saved

        return outcome switch
        {
            BookingOutcome.Booked => Created("/api/portal/appointments", appt),
            BookingOutcome.NotAvailable => BadRequest(new { error = this.T("Portal.NotAvailable") }),
            BookingOutcome.LimitReached => Conflict(new { error = this.T("Portal.LimitReached") }),
            _ => Conflict(new { error = this.T("Portal.SlotTaken") })
        };
    }

    [HttpGet("waitlist")]
    public async Task<IActionResult> GetWaitlist()
    {
        var patient = await ResolvePatientAsync();
        if (patient == null) return Unavailable();
        return Ok(await _waitlist.GetForPatientAsync(patient.Id));
    }

    [HttpPost("waitlist")]
    public async Task<IActionResult> JoinWaitlist()
    {
        var patient = await ResolvePatientAsync();
        if (patient == null) return Unavailable();
        var (outcome, entry) = await _waitlist.JoinAsync(patient);
        if (outcome == WaitlistAddOutcome.AlreadyWaiting)
            return Conflict(new { error = this.T("Waitlist.AlreadyWaiting") });
        if (outcome != WaitlistAddOutcome.Added || entry == null) return Unavailable();
        if (!await this.AuditAsync(_audit, patient.Id, AuditAction.Change, AuditItemKind.Waitlist, entry.Id)) return Unavailable();
        return Created("/api/portal/waitlist", new PortalWaitlistDto(true, entry.JoinedAt));
    }

    [HttpDelete("waitlist")]
    public async Task<IActionResult> LeaveWaitlist()
    {
        var patient = await ResolvePatientAsync();
        if (patient == null) return Unavailable();
        if (!await _waitlist.LeaveAsync(patient.Id)) return NotFound(new { error = this.T("Waitlist.NotOnList") });
        await this.AuditAsync(_audit, patient.Id, AuditAction.Change, AuditItemKind.Waitlist);
        return NoContent();
    }
}
