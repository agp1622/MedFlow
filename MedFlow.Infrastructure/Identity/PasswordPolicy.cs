using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MedFlow.Infrastructure.Identity;

public static class PasswordPolicy
{
    public const int MinimumLength = 10;
}

/// <summary>Asks whether a password has appeared in a known data breach.</summary>
public interface IBreachedPasswordChecker
{
    /// <summary>True only when the password is known to be breached. Lookup problems must answer false (never block sign-up).</summary>
    Task<bool> IsBreachedAsync(string password, CancellationToken ct = default);
}

/// <summary>
/// Have I Been Pwned range API (k-anonymity): only the first 5 characters of the SHA-1 hash leave the server,
/// never the password or the full hash. Disabled with <c>Security:BreachedPasswordCheck=false</c>.
/// </summary>
public sealed class PwnedPasswordChecker : IBreachedPasswordChecker
{
    private static readonly HttpClient Http = new() { BaseAddress = new Uri("https://api.pwnedpasswords.com/"), Timeout = TimeSpan.FromSeconds(2) };
    private readonly bool _enabled;
    private readonly ILogger<PwnedPasswordChecker> _logger;

    public PwnedPasswordChecker(IConfiguration config, ILogger<PwnedPasswordChecker> logger)
    {
        _enabled = config.GetValue("Security:BreachedPasswordCheck", true);
        _logger = logger;
    }

    public async Task<bool> IsBreachedAsync(string password, CancellationToken ct = default)
    {
        if (!_enabled || string.IsNullOrEmpty(password)) return false;
        try
        {
            var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(password)));
            using var request = new HttpRequestMessage(HttpMethod.Get, $"range/{hash[..5]}");
            request.Headers.Add("Add-Padding", "true");
            using var response = await Http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) return false;
            var body = await response.Content.ReadAsStringAsync(ct);
            var suffix = hash[5..];
            foreach (var line in body.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = line.Trim().Split(':');
                if (parts.Length == 2 && parts[0] == suffix) return int.TryParse(parts[1], out var count) && count > 0;
            }
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Breached-password lookup failed; allowing the password");
            return false;
        }
    }
}

/// <summary>
/// Rules beyond length and character classes: not a famous password, does not contain the person's own email or name,
/// and not known to be breached. Error codes are mapped to localized messages by the API.
/// </summary>
public sealed class StrongPasswordValidator : IPasswordValidator<ApplicationUser>
{
    public const string CommonCode = "PasswordCommon";
    public const string PersonalCode = "PasswordContainsPersonalInfo";
    public const string BreachedCode = "PasswordBreached";

    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "password1", "password12", "password123", "password1234", "passw0rd", "passw0rd1", "passw0rd123", "p@ssw0rd", "p@ssword1",
        "qwerty", "qwerty123", "qwertyuiop", "qwerty12345", "123456", "1234567", "12345678", "123456789", "1234567890", "12345678910",
        "0123456789", "1q2w3e4r", "1q2w3e4r5t", "iloveyou", "welcome", "welcome1", "welcome123", "admin", "admin123", "administrator",
        "letmein", "letmein123", "monkey", "dragon", "football", "baseball", "abc123", "abcd1234", "abcdef123", "contrasena", "contrasena1",
        "contraseña", "contraseña1", "contrasena123", "medflow", "medflow123", "medflow2024", "medflow2025", "changeme", "changeme123", "trustno1",
    };

    private readonly IBreachedPasswordChecker _breached;
    public StrongPasswordValidator(IBreachedPasswordChecker breached) => _breached = breached;

    public async Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user, string? password)
    {
        if (string.IsNullOrEmpty(password)) return IdentityResult.Success; // the built-in rules already reject this
        var errors = new List<IdentityError>();

        if (Common.Contains(password))
            errors.Add(new IdentityError { Code = CommonCode, Description = "Password is too common." });

        if (ContainsPersonalInfo(password, user))
            errors.Add(new IdentityError { Code = PersonalCode, Description = "Password contains personal information." });

        // Only look it up when everything else passed: it is a network call
        if (errors.Count == 0 && await _breached.IsBreachedAsync(password))
            errors.Add(new IdentityError { Code = BreachedCode, Description = "Password appeared in a data breach." });

        return errors.Count == 0 ? IdentityResult.Success : IdentityResult.Failed(errors.ToArray());
    }

    private static bool ContainsPersonalInfo(string password, ApplicationUser user)
    {
        var parts = new List<string>();
        var email = user.Email ?? user.UserName;
        if (!string.IsNullOrWhiteSpace(email)) parts.Add(email.Split('@')[0]);
        if (!string.IsNullOrWhiteSpace(user.FirstName)) parts.Add(user.FirstName);
        if (!string.IsNullOrWhiteSpace(user.LastName)) parts.Add(user.LastName);
        // Short fragments would reject too many innocent passwords
        return parts.Any(p => p.Trim().Length >= 4 && password.Contains(p.Trim(), StringComparison.OrdinalIgnoreCase));
    }
}
