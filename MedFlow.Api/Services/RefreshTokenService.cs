using System.Security.Cryptography;
using MedFlow.Core.Entities;
using MedFlow.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Api.Services;

public enum RefreshOutcome { Ok, Invalid }

public record RefreshResult(RefreshOutcome Outcome, string? UserId = null, string? NewToken = null);

public interface IRefreshTokenService
{
    /// <summary>Starts a new sign-in family (or continues one) and returns the raw token. Only its hash is stored.</summary>
    Task<string> IssueAsync(string userId, Guid? familyId = null);

    /// <summary>Exchanges a valid token for a new one in the same family. A reused token revokes the whole family.</summary>
    Task<RefreshResult> RotateAsync(string rawToken);

    /// <summary>Signs out one sign-in (the family of this token). Unknown tokens are ignored.</summary>
    Task RevokeFamilyOfAsync(string rawToken);

    /// <summary>Signs the user out everywhere.</summary>
    Task RevokeAllAsync(string userId);
}

public sealed class RefreshTokenService : IRefreshTokenService
{
    /// <summary>Two tabs can refresh with the same token at nearly the same moment; that is not theft.</summary>
    private static readonly TimeSpan ReuseGrace = TimeSpan.FromSeconds(10);

    private readonly AppDbContext _db;
    private readonly int _lifetimeDays;

    public RefreshTokenService(AppDbContext db, IConfiguration config)
    {
        _db = db;
        _lifetimeDays = Math.Clamp(config.GetValue("Jwt:RefreshExpiryDays", 7), 1, 90);
    }

    public static string Hash(string raw) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();

    public async Task<string> IssueAsync(string userId, Guid? familyId = null)
    {
        var raw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = userId,
            TokenHash = Hash(raw),
            FamilyId = familyId ?? Guid.NewGuid(),
            ExpiresAt = DateTime.UtcNow.AddDays(_lifetimeDays)
        });
        await _db.SaveChangesAsync();
        return raw;
    }

    public async Task<RefreshResult> RotateAsync(string rawToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken) || rawToken.Length > 200) return new(RefreshOutcome.Invalid);
        var hash = Hash(rawToken);
        var token = await _db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash);
        if (token == null) return new(RefreshOutcome.Invalid);

        if (token.RevokedAt != null)
        {
            // Used or signed out already. Quick repeats of a rotated token are a tab race; anything else is reuse.
            var benign = token.Rotated && DateTime.UtcNow - token.RevokedAt.Value < ReuseGrace;
            if (!benign) await RevokeFamilyAsync(token.FamilyId);
            return new(RefreshOutcome.Invalid);
        }
        if (token.ExpiresAt <= DateTime.UtcNow) return new(RefreshOutcome.Invalid);

        token.RevokedAt = DateTime.UtcNow;
        token.Rotated = true;
        await _db.SaveChangesAsync();
        var next = await IssueAsync(token.UserId, token.FamilyId);
        return new(RefreshOutcome.Ok, token.UserId, next);
    }

    public async Task RevokeFamilyOfAsync(string rawToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken) || rawToken.Length > 200) return;
        var hash = Hash(rawToken);
        var token = await _db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash);
        if (token != null) await RevokeFamilyAsync(token.FamilyId);
    }

    public async Task RevokeAllAsync(string userId)
    {
        var live = await _db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null).ToListAsync();
        foreach (var t in live) t.RevokedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
    }

    private async Task RevokeFamilyAsync(Guid familyId)
    {
        var live = await _db.RefreshTokens.Where(t => t.FamilyId == familyId && t.RevokedAt == null).ToListAsync();
        foreach (var t in live) t.RevokedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
    }
}
