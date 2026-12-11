using MedFlow.Api.Localization;
using MedFlow.Api.Extensions;
using MedFlow.Api.Services;
using MedFlow.Core;
using MedFlow.Core.DTOs;
using MedFlow.Infrastructure.Data;
using MedFlow.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using MedFlow.Core.Entities;
using Google.Apis.Auth;
using MedFlow.Core.Interfaces;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Net;

namespace MedFlow.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly IPortalInvitationRepository _invitations;
    private readonly IClinicService _clinics;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly IConfiguration _config;
    private readonly AppDbContext _db;
    private readonly IEmailSender _emailSender;
    private readonly ILogger<AuthController> _logger;
    private readonly ITwoFactorService _twoFactor;
    private readonly IGoogleIdTokenValidator _google;
    private readonly IRefreshTokenService _refreshTokens;

    public AuthController(UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager, IPortalInvitationRepository invitations, IClinicService clinics,
        SignInManager<ApplicationUser> signInManager,
        IConfiguration config, AppDbContext db,
        IEmailSender emailSender, ILogger<AuthController> logger, ITwoFactorService twoFactor, IGoogleIdTokenValidator google, IRefreshTokenService refreshTokens)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _invitations = invitations;
        _clinics = clinics;
        _signInManager = signInManager;
        _config = config;
        _db = db;
        _emailSender = emailSender;
        _logger = logger;
        _twoFactor = twoFactor;
        _google = google;
        _refreshTokens = refreshTokens;
    }

    private async Task AddToRoleAsync(ApplicationUser user, string role)
    {
        if (!await _roleManager.RoleExistsAsync(role))
            await _roleManager.CreateAsync(new IdentityRole(role));
        await _userManager.AddToRoleAsync(user, role);
    }

    /// <param name="refreshToken">A token already issued for this sign-in (refresh); otherwise a new sign-in starts.</param>
    private async Task<AuthResponse> BuildAuthResponseAsync(ApplicationUser user, string? refreshToken = null)
    {
        // Staff roles come from the clinic membership (the token role is for display only; authorization re-reads the
        // membership on every request). A user without an active membership gets no role and therefore no access.
        var identityRoles = await _userManager.GetRolesAsync(user);
        ClinicMembershipInfo? membership = null;
        string role;
        if (identityRoles.Contains(Roles.Patient)) role = Roles.Patient;
        else
        {
            membership = await _clinics.GetMembershipAsync(user.Id);
            role = membership?.Role.ToString() ?? string.Empty;
        }
        var token = user.GenerateToken(_config, role.Length == 0 ? Array.Empty<string>() : new[] { role });
        refreshToken ??= await _refreshTokens.IssueAsync(user.Id);
        var expiryMinutes = int.Parse(_config["Jwt:ExpiryMinutes"] ?? "60");
        return new AuthResponse(token, refreshToken, DateTime.UtcNow.AddMinutes(expiryMinutes),
            new UserDto(user.Id, user.Email!, user.FirstName, user.LastName, user.Specialty, role,
                membership?.ClinicId, membership?.ClinicName));
    }

    /// <summary>Exchanges a refresh token for a new access token and a new refresh token (the old one stops working).</summary>
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh([FromBody] RefreshRequest req)
    {
        var result = await _refreshTokens.RotateAsync(req.RefreshToken);
        if (result.Outcome != RefreshOutcome.Ok) return Unauthorized(new { error = this.T("Auth.InvalidRefreshToken") });

        var user = await _userManager.FindByIdAsync(result.UserId!);
        if (user == null || await _userManager.IsLockedOutAsync(user))
        {
            await _refreshTokens.RevokeFamilyOfAsync(result.NewToken!);
            return Unauthorized(new { error = this.T("Auth.InvalidRefreshToken") });
        }
        return Ok(await BuildAuthResponseAsync(user, result.NewToken));
    }

    /// <summary>Signs out this device. Always succeeds so the client can clear its session either way.</summary>
    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromBody] RefreshRequest req)
    {
        await _refreshTokens.RevokeFamilyOfAsync(req.RefreshToken);
        return NoContent();
    }

    /// <summary>Signs the caller out of every device. Access tokens already issued expire on their own within minutes.</summary>
    [HttpPost("logout-all")]
    [Microsoft.AspNetCore.Authorization.Authorize]
    public async Task<IActionResult> LogoutAll()
    {
        await _refreshTokens.RevokeAllAsync(User.GetUserId());
        return NoContent();
    }

    [HttpPost("register")]
    [EnableRateLimiting("auth-login")]
    public async Task<ActionResult<AuthResponse>> Register([FromBody] RegisterRequest req)
    {
        var existing = await _userManager.FindByEmailAsync(req.Email);
        if (existing != null) return BadRequest(new { error = this.T("Auth.EmailRegistered") });

        var user = new ApplicationUser
        {
            UserName = req.Email,
            Email = req.Email,
            FirstName = req.FirstName,
            LastName = req.LastName,
            Specialty = req.Specialty,
            EmailConfirmed = !EmailVerificationRequired
        };

        var result = await _userManager.CreateAsync(user, req.Password);
        if (!result.Succeeded)
            return BadRequest(new { errors = this.IdentityMessages(result) });

        // Create linked Doctor record
        var doctor = new Doctor
        {
            UserId = user.Id,
            FirstName = req.FirstName,
            LastName = req.LastName,
            Specialty = req.Specialty
        };
        _db.Doctors.Add(doctor);
        await _db.SaveChangesAsync();
        // Every registered doctor owns a clinic of their own
        await _clinics.ProvisionOwnerAsync(user.Id, $"{user.FirstName} {user.LastName}");

        if (EmailVerificationRequired)
        {
            await SendVerificationEmailAsync(user);
            return Ok(new { verificationRequired = true, email = user.Email, message = this.T("Auth.VerificationSent") });
        }

        return Ok(await BuildAuthResponseAsync(user));
    }

    private bool EmailVerificationRequired => _config.GetValue("Security:RequireEmailVerification", true);

    private string FrontendUrl =>
        (_config.GetSection("AllowedOrigins").Get<string[]>()?.FirstOrDefault() ?? "http://localhost:5173").TrimEnd('/');

    private IActionResult EmailNotVerified() =>
        StatusCode(StatusCodes.Status403Forbidden, new { code = "email_not_verified", error = this.T("Auth.EmailNotVerified") });

    /// <summary>Mails a one-time confirmation link in the language of the current request. Delivery failures never break the caller.</summary>
    private async Task SendVerificationEmailAsync(ApplicationUser user)
    {
        try
        {
            var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);
            var link = $"{FrontendUrl}/verify-email?token={WebUtility.UrlEncode(token)}&email={WebUtility.UrlEncode(user.Email)}";
            await _emailSender.SendAsync(user.Email!, this.T("Email.Verify.Subject"),
                $"<p>{this.T("Email.Verify.Hello", WebUtility.HtmlEncode(user.FirstName))}</p>" +
                $"<p>{this.T("Email.Verify.Body")}</p>" +
                $"<p><a href=\"{link}\">{this.T("Email.Verify.Button")}</a></p>" +
                $"<p>{this.T("Email.Verify.Ignore")}</p><p>{this.T("Email.Signature")}</p>");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send the verification email for user {UserId}", user.Id);
        }
    }

    /// <summary>Confirms the address behind an emailed link and signs the user in.</summary>
    [HttpPost("verify-email")]
    [EnableRateLimiting("auth-login")]
    public async Task<IActionResult> VerifyEmail([FromBody] VerifyEmailRequest req)
    {
        var invalid = BadRequest(new { error = this.T("Auth.InvalidVerificationLink") });
        var user = string.IsNullOrWhiteSpace(req.Email) ? null : await _userManager.FindByEmailAsync(req.Email);
        if (user == null || string.IsNullOrWhiteSpace(req.Token)) return invalid;

        if (!user.EmailConfirmed)
        {
            var result = await _userManager.ConfirmEmailAsync(user, req.Token);
            if (!result.Succeeded) return invalid;
        }
        else
        {
            // Already confirmed: a replayed link must not mint a session
            return invalid;
        }

        if (await _twoFactor.IsEnabledAsync(user.Id)) return Ok(TwoFactorChallenge(user));
        return Ok(await BuildAuthResponseAsync(user));
    }

    /// <summary>Sends a fresh verification link. The answer never reveals whether the address is registered.</summary>
    [HttpPost("resend-verification")]
    [EnableRateLimiting("forgot-password")]
    public async Task<IActionResult> ResendVerification([FromBody] ForgotPasswordRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Email) || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(req.Email))
            return BadRequest(new { errors = new[] { this.T("Auth.ValidEmailRequired") } });

        var user = await _userManager.FindByEmailAsync(req.Email);
        if (user != null && !user.EmailConfirmed && await _userManager.HasPasswordAsync(user))
            await SendVerificationEmailAsync(user);
        return Ok(new { message = this.T("Auth.VerificationRequested") });
    }

    [HttpPost("login")]
    [EnableRateLimiting("auth-login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
    {
        var user = await _userManager.FindByEmailAsync(req.Email);
        if (user == null) return Unauthorized(new { error = this.T("Auth.InvalidCredentials") });

        // 2FA accounts: a correct password only earns a challenge. Their failure counter is not reset by it.
        if (await _twoFactor.IsEnabledAsync(user.Id))
        {
            return await _twoFactor.CheckPasswordForChallengeAsync(user.Id, req.Password) switch
            {
                SecondFactorResult.Ok => user.EmailConfirmed ? Ok(TwoFactorChallenge(user)) : EmailNotVerified(),
                SecondFactorResult.LockedOut => Unauthorized(new { error = this.T("Auth.AccountLocked") }),
                _ => Unauthorized(new { error = this.T("Auth.InvalidCredentials") })
            };
        }

        var result = await _signInManager.CheckPasswordSignInAsync(user, req.Password, lockoutOnFailure: true);
        if (!result.Succeeded)
        {
            if (result.IsLockedOut) return Unauthorized(new { error = this.T("Auth.AccountLocked") });
            return Unauthorized(new { error = this.T("Auth.InvalidCredentials") });
        }

        // Only someone who proved the password learns the account exists but is unverified
        if (!user.EmailConfirmed) return EmailNotVerified();

        return Ok(await BuildAuthResponseAsync(user));
    }

    [HttpPost("google-login")]
    [EnableRateLimiting("auth-login")]
    public async Task<IActionResult> GoogleLogin([FromBody] GoogleLoginRequest req)
    {
        try
        {
            var payload = await _google.ValidateAsync(req.Credential, _config["Authentication:Google:ClientId"]!);

            var user = await _userManager.FindByEmailAsync(payload.Email);
            // Portal (patient) accounts sign in with email/password only. The Google token has already
            // been verified, so the caller owns this address and a specific message leaks nothing.
            if (user != null && await _userManager.IsInRoleAsync(user, Roles.Patient))
                return StatusCode(StatusCodes.Status403Forbidden, new
                {
                    code = "patient_account",
                    error = this.T("Auth.PatientAccountGoogle")
                });

            if (user == null)
            {
                user = new ApplicationUser
                {
                    UserName = payload.Email,
                    Email = payload.Email,
                    FirstName = payload.GivenName ?? "Unknown",
                    LastName = payload.FamilyName ?? "Unknown",
                    Specialty = "General Practice", // Default for Google Sign-In
                    EmailConfirmed = true // Google has verified the address
                };

                var result = await _userManager.CreateAsync(user); // No password for Google Sign-In users
                if (!result.Succeeded)
                    return BadRequest(new { errors = this.IdentityMessages(result) });

                // Create linked Doctor record
                var doctor = new Doctor
                {
                    UserId = user.Id,
                    FirstName = user.FirstName,
                    LastName = user.LastName,
                    Specialty = user.Specialty
                };
                _db.Doctors.Add(doctor);
                await _db.SaveChangesAsync();
                await _clinics.ProvisionOwnerAsync(user.Id, $"{user.FirstName} {user.LastName}");
            }

            if (!user.EmailConfirmed)
            {
                user.EmailConfirmed = true; // a verified Google token proves control of the address
                await _userManager.UpdateAsync(user);
            }

            // Google has verified the address, but a user who turned on MedFlow 2FA is never let past it
            if (await _twoFactor.IsEnabledAsync(user.Id)) return Ok(TwoFactorChallenge(user));

            return Ok(await BuildAuthResponseAsync(user));
        }
        catch (InvalidJwtException)
        {
            return Unauthorized(new { error = this.T("Auth.InvalidGoogleToken") });
        }
    }

    private TwoFactorChallengeResponse TwoFactorChallenge(ApplicationUser user)
    {
        var (token, expires) = user.GenerateTwoFactorChallenge(_config);
        return new TwoFactorChallengeResponse(true, token, expires);
    }

    /// <summary>Exchanges a challenge plus a current authenticator code for the real session. Every failure reads the same.</summary>
    [HttpPost("2fa/verify")]
    [EnableRateLimiting("two-factor")]
    public Task<IActionResult> VerifyTwoFactor([FromBody] TwoFactorVerifyRequest req) =>
        CompleteTwoFactorAsync(req.ChallengeToken, (id) => _twoFactor.VerifyCodeAsync(id, req.Code ?? string.Empty));

    [HttpPost("2fa/recovery")]
    [EnableRateLimiting("two-factor")]
    public Task<IActionResult> RecoverTwoFactor([FromBody] TwoFactorRecoveryRequest req) =>
        CompleteTwoFactorAsync(req.ChallengeToken, (id) => _twoFactor.VerifyRecoveryCodeAsync(id, req.RecoveryCode ?? string.Empty));

    private async Task<IActionResult> CompleteTwoFactorAsync(string? challenge, Func<string, Task<SecondFactorResult>> verify)
    {
        var invalid = Unauthorized(new { error = this.T("TwoFactor.InvalidCode") });
        var userId = JwtExtensions.ValidateTwoFactorChallenge(challenge, _config);
        if (userId == null) return invalid;

        switch (await verify(userId))
        {
            case SecondFactorResult.LockedOut:
                return Unauthorized(new { error = this.T("Auth.AccountLocked") });
            case SecondFactorResult.Ok:
                var user = await _userManager.FindByIdAsync(userId);
                if (user == null) return invalid;
                _logger.LogInformation("Second factor completed for user {UserId}", userId);
                return Ok(await BuildAuthResponseAsync(user));
            default:
                return invalid;
        }
    }

    [HttpPost("accept-invitation")]
    [EnableRateLimiting("accept-invitation")]
    public async Task<IActionResult> AcceptInvitation([FromBody] AcceptInvitationRequest req)
    {
        var invalid = this.T("Auth.InvalidInvitation");

        if (req.Password != req.ConfirmPassword)
            return BadRequest(new { errors = new[] { this.T("Auth.PasswordsMismatch") } });

        var found = await _invitations.FindValidAsync(req.Token, req.Email);
        if (found == null) return BadRequest(new { error = invalid });
        var (invitation, patient) = found.Value;

        var user = await _userManager.FindByEmailAsync(patient.Email);
        if (user == null)
        {
            user = new ApplicationUser
            {
                UserName = patient.Email,
                Email = patient.Email,
                EmailConfirmed = true, // the invitation proved control of this address
                FirstName = patient.FirstName,
                LastName = patient.LastName,
                Specialty = string.Empty
            };
            var created = await _userManager.CreateAsync(user, req.Password);
            if (!created.Succeeded)
                return BadRequest(new { errors = this.IdentityMessages(created) });
            await AddToRoleAsync(user, Roles.Patient);
        }
        else
        {
            // Re-invitation after revoked access: reuse the old patient account.
            // Any other kind of account (e.g. a doctor) must never be taken over.
            if (!await _userManager.IsInRoleAsync(user, Roles.Patient) ||
                await _db.Patients.AnyAsync(p => p.PortalUserId == user.Id))
                return BadRequest(new { error = invalid });

            var resetToken = await _userManager.GeneratePasswordResetTokenAsync(user);
            var reset = await _userManager.ResetPasswordAsync(user, resetToken, req.Password);
            if (!reset.Succeeded)
                return BadRequest(new { errors = this.IdentityMessages(reset) });
        }

        await _invitations.MarkUsedAsync(invitation, patient, user.Id);
        _logger.LogInformation("Portal invitation accepted for patient {PatientId}", patient.Id);
        return Ok(await BuildAuthResponseAsync(user));
    }

    /// <summary>Public, rate limited. Every failure looks the same so nothing about invitations or accounts leaks.</summary>
    [HttpPost("accept-staff-invitation")]
    [EnableRateLimiting("staff-invitation")]
    public async Task<IActionResult> AcceptStaffInvitation([FromBody] AcceptStaffInvitationRequest req)
    {
        var invalid = this.T("Auth.InvalidInvitation");

        if (req.Password != req.ConfirmPassword)
            return BadRequest(new { errors = new[] { this.T("Auth.PasswordsMismatch") } });
        if (string.IsNullOrWhiteSpace(req.FirstName) || string.IsNullOrWhiteSpace(req.LastName)
            || req.FirstName.Length > 100 || req.LastName.Length > 100)
            return BadRequest(new { errors = new[] { this.T("Staff.NameRequired") } });

        var invitation = await _clinics.FindValidInvitationAsync(req.Token, req.Email);
        if (invitation == null) return BadRequest(new { error = invalid });
        // An address that has an account by now (staff, doctor or patient) is never taken over
        if (await _userManager.FindByEmailAsync(invitation.Email) != null) return BadRequest(new { error = invalid });

        var specialty = invitation.Role == ClinicRole.Doctor
            ? (string.IsNullOrWhiteSpace(req.Specialty) ? "General Practice" : req.Specialty.Trim())
            : string.Empty;
        var user = new ApplicationUser
        {
            UserName = invitation.Email,
            Email = invitation.Email,
            EmailConfirmed = true, // the invitation proved control of this address
            FirstName = req.FirstName.Trim(),
            LastName = req.LastName.Trim(),
            Specialty = specialty
        };
        var created = await _userManager.CreateAsync(user, req.Password);
        if (!created.Succeeded) return BadRequest(new { errors = this.IdentityMessages(created) });

        if (!await _clinics.AcceptInvitationAsync(invitation, user.Id, user.FirstName, user.LastName, specialty))
        {
            await _userManager.DeleteAsync(user);
            return BadRequest(new { error = invalid });
        }
        _logger.LogInformation("Staff invitation accepted for clinic {ClinicId} as {Role}", invitation.ClinicId, invitation.Role);
        return Ok(await BuildAuthResponseAsync(user));
    }

    [HttpPost("forgot-password")]
    [EnableRateLimiting("forgot-password")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Email) || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(req.Email))
            return BadRequest(new { errors = new[] { this.T("Auth.ValidEmailRequired") } });

        var genericMessage = this.T("Auth.ResetRequested");
        var frontendUrl = FrontendUrl;

        try
        {
            var user = await _userManager.FindByEmailAsync(req.Email);
            if (user == null)
            {
                _logger.LogInformation("Password reset requested for unregistered email");
            }
            else if (await _userManager.HasPasswordAsync(user))
            {
                // Rotate the security stamp so any previously issued, unused reset link (which was
                // derived from the old stamp) becomes invalid as soon as a new one is issued, not
                // only once a token is actually consumed (FR-008 / spec.md Edge Cases).
                await _userManager.UpdateSecurityStampAsync(user);
                var token = await _userManager.GeneratePasswordResetTokenAsync(user);
                var link = $"{frontendUrl}/reset-password?token={WebUtility.UrlEncode(token)}&email={WebUtility.UrlEncode(user.Email)}";
                await _emailSender.SendAsync(user.Email!, "Reset your MedFlow password",
                    $"<p>Hello {WebUtility.HtmlEncode(user.FirstName)},</p>" +
                    "<p>We received a request to reset your <strong>MedFlow</strong> password. Click the link below to choose a new one:</p>" +
                    $"<p><a href=\"{link}\">Reset my password</a></p>" +
                    "<p>If you did not request this, you can safely ignore this email.</p><p>— The MedFlow team</p>");
                _logger.LogInformation("Password reset email sent for user {UserId}", user.Id);
            }
            else
            {
                await _emailSender.SendAsync(user.Email!, "Sign in to MedFlow with Google",
                    $"<p>Hello {WebUtility.HtmlEncode(user.FirstName)},</p>" +
                    "<p>Your <strong>MedFlow</strong> account uses Google Sign-In and has no password to reset.</p>" +
                    $"<p>Please <a href=\"{frontendUrl}/login\">go to MedFlow</a> and choose \"Sign in with Google\".</p>" +
                    "<p>— The MedFlow team</p>");
                _logger.LogInformation("Google sign-in guidance email sent for user {UserId}", user.Id);
            }
        }
        catch (Exception ex)
        {
            // Never change the response based on delivery outcome (no enumeration signal)
            _logger.LogError(ex, "Failed to process password reset request");
        }

        return Ok(new { message = genericMessage });
    }

    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest req)
    {
        var invalidLink = this.T("Auth.InvalidResetLink");

        if (req.NewPassword != req.ConfirmPassword)
            return BadRequest(new { errors = new[] { this.T("Auth.PasswordsMismatch") } });

        var user = string.IsNullOrWhiteSpace(req.Email) ? null : await _userManager.FindByEmailAsync(req.Email);
        if (user == null || string.IsNullOrWhiteSpace(req.Token))
            return BadRequest(new { error = invalidLink });

        var result = await _userManager.ResetPasswordAsync(user, req.Token, req.NewPassword);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken)))
            {
                _logger.LogWarning("Password reset failed (invalid token) for user {UserId}", user.Id);
                return BadRequest(new { error = invalidLink });
            }
            return BadRequest(new { errors = this.IdentityMessages(result) });
        }

        await _userManager.SetLockoutEndDateAsync(user, null);
        await _userManager.ResetAccessFailedCountAsync(user);
        // A reset means the old password may be compromised: every session must sign in again
        await _refreshTokens.RevokeAllAsync(user.Id);
        _logger.LogInformation("Password reset completed for user {UserId}", user.Id);

        return Ok(new { message = this.T("Auth.PasswordReset") });
    }
}
