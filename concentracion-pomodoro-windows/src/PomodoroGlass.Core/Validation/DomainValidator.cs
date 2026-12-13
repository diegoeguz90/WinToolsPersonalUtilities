using System.Text.RegularExpressions;

namespace PomodoroGlass.Core.Validation;

public static partial class DomainValidator
{
    [GeneratedRegex(@"^(?=.{1,253}$)(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex DomainRegex();

    /// <summary>
    /// Normalizes a user-entered URL or host string into a clean lowercase domain.
    /// Example: "https://www.youtube.com/watch?v=123" -> "youtube.com".
    /// </summary>
    public static string? Normalize(string? rawInput)
    {
        if (string.IsNullOrWhiteSpace(rawInput))
        {
            return null;
        }

        string trimmed = rawInput.Trim().ToLowerInvariant();

        // Reject inputs containing internal whitespace or control characters early.
        foreach (char c in trimmed)
        {
            if (char.IsWhiteSpace(c) || char.IsControl(c))
            {
                return null;
            }
        }

        if (!trimmed.Contains("://", StringComparison.Ordinal))
        {
            trimmed = $"https://{trimmed}";
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri))
        {
            return null;
        }

        string host = uri.Host.ToLowerInvariant();
        if (string.IsNullOrEmpty(host))
        {
            return null;
        }

        if (host.StartsWith("www.", StringComparison.Ordinal))
        {
            host = host[4..];
        }

        if (host.EndsWith('.'))
        {
            host = host[..^1];
        }

        return IsValidDomain(host) ? host : null;
    }

    /// <summary>
    /// Strict RFC-compliant hostname validation for Windows hosts file safety.
    /// Rejects whitespace, newlines, shell metacharacters, IP addresses, or localhost.
    /// </summary>
    public static bool IsValidDomain(string? domain)
    {
        if (string.IsNullOrEmpty(domain) || domain.Length > 253)
        {
            return false;
        }

        if (domain == "localhost" || domain.EndsWith(".local", StringComparison.Ordinal))
        {
            return false;
        }

        return DomainRegex().IsMatch(domain);
    }
}
