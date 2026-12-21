using System.Net;
using System.Security.Claims;
using MedFlow.Api.Authorization;
using MedFlow.Api.Extensions;
using MedFlow.Api.Localization;
using MedFlow.Api.Services;
using MedFlow.Core;
using MedFlow.Core.DTOs;
using MedFlow.Core.Enums;
using MedFlow.Core.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using MedFlow.Infrastructure.Data;

namespace MedFlow.Api.Controllers;

/// <summary>Clinic side of the secure patient thread. One thread per patient; staff only ever see their own clinic's patients.</summary>
[ApiController]
[Route("api/messages")]
[HasPermission(Permission.MessagesManage)]
public class MessagesController : ControllerBase
{
    private readonly IMessagingService _messages;
    private readonly IAuditService _audit;
    private readonly AppDbContext _db;
    private readonly IEmailSender _email;
    private readonly IConfiguration _config;
    private readonly ILogger<MessagesController> _logger;

    public MessagesController(IMessagingService messages, IAuditService audit, AppDbContext db, IEmailSender email, IConfiguration config, ILogger<MessagesController> logger)
    {
        _messages = messages; _audit = audit; _db = db; _email = email; _config = config; _logger = logger;
    }

    /// <summary>Patients with messages, unread first then newest.</summary>
    [HttpGet("threads")]
    public async Task<ActionResult<IReadOnlyList<MessageThreadDto>>> Threads() =>
        Ok(await _messages.ThreadsAsync(this.GetScope().ClinicId));

    /// <summary>Patient messages nobody on the team has opened yet (shown on the dashboard).</summary>
    [HttpGet("unread-count")]
    public async Task<ActionResult<UnreadMessagesDto>> Unread() =>
        Ok(new UnreadMessagesDto(await _messages.UnreadForClinicAsync(this.GetScope().ClinicId)));

    [HttpGet("patient/{patientId:int}")]
    public async Task<IActionResult> Thread(int patientId)
    {
        var scope = this.GetScope();
        if (!await InClinicAsync(patientId, scope.ClinicId)) return NotFound();
        if (!await this.AuditAsync(_audit, patientId, AuditAction.View, AuditItemKind.Message)) return NotFound();
        return Ok(await _messages.ListAsync(scope.ClinicId, patientId));
    }

    /// <summary>Marks what the patient wrote as read by the team.</summary>
    [HttpPost("patient/{patientId:int}/read")]
    public async Task<IActionResult> MarkRead(int patientId)
    {
        var scope = this.GetScope();
        if (!await InClinicAsync(patientId, scope.ClinicId)) return NotFound();
        await _messages.MarkReadAsync(scope.ClinicId, patientId, readerIsPatient: false);
        return NoContent();
    }

    [HttpPost("patient/{patientId:int}")]
    [EnableRateLimiting("messages")]
    [RequestSizeLimit(MessagingService.MaxFileBytes + 64 * 1024)]
    public async Task<IActionResult> Send(int patientId, [FromForm] string? body, IFormFile? file)
    {
        var scope = this.GetScope();
        var patient = await _db.Patients.FirstOrDefaultAsync(p => p.Id == patientId && p.ClinicId == scope.ClinicId);
        if (patient == null) return NotFound();
        if (string.IsNullOrEmpty(patient.PortalUserId))
            return BadRequest(new { errors = new[] { this.T("Messages.PatientHasNoPortal") } });
        if (!await this.AuditAsync(_audit, patientId, AuditAction.Change, AuditItemKind.Message)) return NotFound();

        var name = $"{User.FindFirstValue(ClaimTypes.GivenName)} {User.FindFirstValue(ClaimTypes.Surname)}".Trim();
        var result = await _messages.SendAsync(patient, fromPatient: false, User.GetUserId(), name.Length == 0 ? "MedFlow" : name, body, file);
        if (result.Outcome != SendOutcome.Sent) return BadRequest(new { errors = new[] { this.T(KeyFor(result.Outcome)) } });

        if (result.NotifyOtherSide) await NotifyPatientAsync(patient);
        return Ok(result.Message);
    }

    internal static string KeyFor(SendOutcome o) => o switch
    {
        SendOutcome.Empty => "Messages.Empty",
        SendOutcome.TooLong => "Messages.TooLong",
        SendOutcome.FileTooLarge => "Messages.FileTooLarge",
        _ => "Messages.BadFile",
    };

    private Task<bool> InClinicAsync(int patientId, int clinicId) =>
        _db.Patients.AnyAsync(p => p.Id == patientId && p.ClinicId == clinicId);

    /// <summary>A heads-up with no message content in it. A mail failure never fails the send.</summary>
    private async Task NotifyPatientAsync(MedFlow.Core.Entities.Patient patient)
    {
        if (string.IsNullOrWhiteSpace(patient.Email)) return;
        try
        {
            var origin = (_config.GetSection("AllowedOrigins").Get<string[]>()?.FirstOrDefault() ?? "http://localhost:5173").TrimEnd('/');
            await _email.SendAsync(patient.Email, this.T("Email.NewMessage.Subject"),
                $"<p>{this.T("Email.Verify.Hello", WebUtility.HtmlEncode(patient.FirstName))}</p><p>{this.T("Email.NewMessage.Body")}</p>" +
                $"<p><a href=\"{origin}/login\">{this.T("Email.NewMessage.Button")}</a></p><p>{this.T("Email.Signature")}</p>");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send the new message notification for patient {PatientId}", patient.Id);
        }
    }
}
