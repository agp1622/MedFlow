namespace MedFlow.Api.Configuration;

/// <summary>
/// Fails fast at startup, outside Development/Testing, when CORS origins or allowed hosts are unsafe:
/// wildcards, placeholders, malformed or non-HTTPS origins. Messages name the setting, never a secret.
/// </summary>
public static class HostingConfigValidator
{
    private static readonly string[] PlaceholderMarkers = ["your_", "change", "placeholder", "example.", "replace"];

    public static void Validate(string[]? allowedOrigins, string? allowedHosts, IHostEnvironment environment)
    {
        if (environment.IsDevelopment() || environment.IsEnvironment("Testing"))
            return;

        var hosts = (allowedHosts ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (hosts.Length == 0)
            throw new InvalidOperationException("AllowedHosts is not configured. Set it to the API's public host name (AllowedHosts environment variable).");
        if (hosts.Any(h => h == "*" || h.StartsWith("*:", StringComparison.Ordinal)))
            throw new InvalidOperationException("AllowedHosts must not be a wildcard outside Development. List the exact host names.");
        if (hosts.Any(IsPlaceholder))
            throw new InvalidOperationException("AllowedHosts contains a placeholder value. Configure the real host names.");

        var origins = allowedOrigins?.Where(o => !string.IsNullOrWhiteSpace(o)).Select(o => o.Trim()).ToArray() ?? [];
        if (origins.Length == 0)
            throw new InvalidOperationException("AllowedOrigins is not configured. Set it to the exact URL of the web client (AllowedOrigins__0).");

        foreach (var origin in origins)
        {
            if (origin.Contains('*'))
                throw new InvalidOperationException("AllowedOrigins must not contain wildcards outside Development.");
            if (IsPlaceholder(origin))
                throw new InvalidOperationException("AllowedOrigins contains a placeholder value. Configure the real client URL.");
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
                || uri.PathAndQuery != "/" || !string.IsNullOrEmpty(uri.Fragment))
                throw new InvalidOperationException("Each AllowedOrigins entry must be an origin like https://app.example.com (scheme and host only).");
            if (uri.Scheme == Uri.UriSchemeHttp && !uri.IsLoopback)
                throw new InvalidOperationException("AllowedOrigins must use https outside Development (http is only accepted for localhost).");
        }
    }

    private static bool IsPlaceholder(string value) =>
        PlaceholderMarkers.Any(m => value.Contains(m, StringComparison.OrdinalIgnoreCase));
}
