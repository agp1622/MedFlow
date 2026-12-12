using MedFlow.Api.Authorization;
using MedFlow.Api.Localization;
using MedFlow.Core;
using MedFlow.Core.DTOs;
using MedFlow.Core.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MedFlow.Api.Controllers;

/// <summary>The caller's own clinic. Readable by every active staff member; renaming is an Owner action.</summary>
[ApiController]
[Route("api/clinic")]
[HasPermission(Permission.ClinicRead)]
public class ClinicController : ControllerBase
{
    private readonly IClinicService _clinics;
    public ClinicController(IClinicService clinics) => _clinics = clinics;

    [HttpGet]
    [AllowWithoutTwoFactor]
    public async Task<ActionResult<ClinicDto>> Get()
    {
        var dto = await _clinics.GetClinicAsync(this.GetScope());
        return dto == null ? NotFound() : Ok(dto);
    }

    [HttpPut]
    [HasPermission(Permission.StaffManage)]
    public async Task<ActionResult<ClinicDto>> Rename([FromBody] RenameClinicRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Name) || req.Name.Trim().Length > 200)
            return BadRequest(new { errors = new[] { this.T("Clinic.NameRequired") } });
        var dto = await _clinics.RenameAsync(this.GetScope(), req.Name);
        return dto == null ? NotFound() : Ok(dto);
    }

    /// <summary>
    /// Turns the clinic-wide two-step verification requirement on or off. Turning it on needs the Owner's own account
    /// to have it already, so the Owner can not lock themselves out.
    /// </summary>
    [HttpPut("security")]
    [HasPermission(Permission.StaffManage)]
    public async Task<ActionResult<ClinicDto>> SetSecurity([FromBody] SetClinicSecurityRequest req, [FromServices] ITwoFactorService twoFactor)
    {
        var scope = this.GetScope();
        if (req.RequireTwoFactor && !await twoFactor.IsEnabledAsync(scope.UserId))
            return BadRequest(new { errors = new[] { this.T("Clinic.TwoFactorOwnerFirst") } });
        var dto = await _clinics.SetRequireTwoFactorAsync(scope, req.RequireTwoFactor);
        return dto == null ? NotFound() : Ok(dto);
    }


    /// <summary>The clinic profile the first-login wizard fills in.</summary>
    [HttpGet("profile")]
    [AllowWithoutTwoFactor]
    public async Task<ActionResult<ClinicProfileDto>> Profile()
    {
        var dto = await _clinics.GetProfileAsync(this.GetScope());
        return dto == null ? NotFound() : Ok(dto);
    }

    [HttpPut("profile")]
    [HasPermission(Permission.StaffManage)]
    public async Task<ActionResult<ClinicProfileDto>> UpdateProfile([FromBody] UpdateClinicProfileRequest req)
    {
        var (profile, errors) = await _clinics.UpdateProfileAsync(this.GetScope(), req);
        if (errors.Count > 0) return BadRequest(new { errors = errors.Select(e => this.T(e)).ToArray() });
        return profile == null ? NotFound() : Ok(profile);
    }

    /// <summary>Marks the wizard as finished (or skipped) so it is not shown again.</summary>
    [HttpPost("onboarding/complete")]
    [HasPermission(Permission.StaffManage)]
    public async Task<IActionResult> CompleteOnboarding() =>
        await _clinics.CompleteOnboardingAsync(this.GetScope()) ? NoContent() : NotFound();

    private const int MaxLogoBytes = 256 * 1024;

    /// <summary>Uploads the clinic logo. The type is decided by the file's own bytes, never by its name or declared type.</summary>
    [HttpPut("logo")]
    [HasPermission(Permission.StaffManage)]
    [RequestSizeLimit(MaxLogoBytes + 4096)]
    public async Task<IActionResult> SetLogo(IFormFile? file)
    {
        if (file == null || file.Length == 0 || file.Length > MaxLogoBytes)
            return BadRequest(new { errors = new[] { this.T("Clinic.LogoInvalid") } });
        using var ms = new MemoryStream();
        await file.CopyToAsync(ms);
        var bytes = ms.ToArray();
        var type = SniffImage(bytes);
        if (type == null) return BadRequest(new { errors = new[] { this.T("Clinic.LogoInvalid") } });
        return await _clinics.SetLogoAsync(this.GetScope(), bytes, type) ? NoContent() : NotFound();
    }

    [HttpGet("logo")]
    [AllowWithoutTwoFactor]
    public async Task<IActionResult> GetLogo()
    {
        var logo = await _clinics.GetLogoAsync(this.GetScope());
        if (logo == null) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Cache-Control"] = "private, no-store";
        return File(logo.Value.Data, logo.Value.ContentType);
    }

    [HttpDelete("logo")]
    [HasPermission(Permission.StaffManage)]
    public async Task<IActionResult> RemoveLogo() =>
        await _clinics.SetLogoAsync(this.GetScope(), null, null) ? NoContent() : NotFound();

    private static string? SniffImage(byte[] b)
    {
        if (b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return "image/png";
        if (b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "image/jpeg";
        if (b.Length > 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P') return "image/webp";
        return null;
    }

    /// <summary>Adds a few demo patients and appointments to explore the app. Safe to call twice.</summary>
    [HttpPost("sample-data")]
    [HasPermission(Permission.StaffManage)]
    public async Task<IActionResult> AddSampleData([FromServices] MedFlow.Api.Services.ISampleDataService samples) =>
        Ok(new { samplePatients = await samples.AddAsync(this.GetScope()) });

    /// <summary>Removes the demo data again, in one step.</summary>
    [HttpDelete("sample-data")]
    [HasPermission(Permission.StaffManage)]
    public async Task<IActionResult> RemoveSampleData([FromServices] MedFlow.Api.Services.ISampleDataService samples) =>
        Ok(new { removed = await samples.RemoveAsync(this.GetScope()) });

    /// <summary>Active Owners and Doctors that can be the treating doctor of a patient or appointment.</summary>
    [HttpGet("doctors")]
    public async Task<ActionResult<IReadOnlyList<ClinicDoctorDto>>> Doctors() =>
        Ok(await _clinics.GetDoctorsAsync(this.GetScope()));
}
