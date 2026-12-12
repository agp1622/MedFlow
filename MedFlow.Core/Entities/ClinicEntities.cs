namespace MedFlow.Core.Entities;

/// <summary>Implemented by every record that belongs to exactly one clinic.</summary>
public interface IClinicScoped
{
    int ClinicId { get; set; }
}

public class Clinic : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    /// <summary>Concurrency token rotated on every membership change so concurrent last-owner changes collide.</summary>
    public Guid Stamp { get; set; } = Guid.NewGuid();
    /// <summary>When true every staff member must have two-step verification turned on to use the app.</summary>
    public bool RequireTwoFactor { get; set; }

    // Profile filled in by the first-login wizard
    public string? Address { get; set; }
    public string? TaxId { get; set; }
    public string? Specialty { get; set; }
    /// <summary>Preferred language of the clinic ("es" or "en").</summary>
    public string Language { get; set; } = "es";
    /// <summary>Opening and closing time as HH:mm.</summary>
    public string? OpeningTime { get; set; }
    public string? ClosingTime { get; set; }
    /// <summary>Comma separated days the clinic is open (0 = Sunday .. 6 = Saturday).</summary>
    public string? WorkingDays { get; set; }
    public byte[]? LogoData { get; set; }
    public string? LogoContentType { get; set; }
    /// <summary>Null until the Owner finishes (or skips) the first-login wizard.</summary>
    public DateTime? OnboardingCompletedAt { get; set; }
}

/// <summary>One user's membership of one clinic (a user belongs to at most one clinic). Deactivated members keep their row.</summary>
public class ClinicMember : BaseEntity
{
    public int ClinicId { get; set; }
    public string UserId { get; set; } = string.Empty;
    public ClinicRole Role { get; set; }
    public bool IsActive { get; set; } = true;
}

public class StaffInvitation : BaseEntity
{
    public int ClinicId { get; set; }
    public string Email { get; set; } = string.Empty;
    public ClinicRole Role { get; set; }
    public string TokenHash { get; set; } = string.Empty; // SHA-256 of the emailed token
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }                 // set on acceptance, supersede or revoke
    public string InvitedByUserId { get; set; } = string.Empty;
}

/// <summary>
/// A refresh token. Only its SHA-256 hash is stored. Tokens rotate on every use and belong to a family (one sign-in);
/// presenting an already-used token revokes the whole family.
/// </summary>
public class RefreshToken : BaseEntity
{
    public string UserId { get; set; } = string.Empty;
    public string TokenHash { get; set; } = string.Empty;
    public Guid FamilyId { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public bool Rotated { get; set; }   // revoked because it was exchanged for a new token (as opposed to a logout)
}
