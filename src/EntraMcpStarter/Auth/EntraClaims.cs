using System.Security.Claims;

namespace EntraMcpStarter.Auth;

public sealed record EntraClaims(
    string Sub,
    string? Oid,
    string? Tid,
    string? PreferredUsername,
    IReadOnlySet<string> Scopes,
    IReadOnlySet<string> Roles)
{
    public static EntraClaims Anonymous { get; } = new(
        Sub: "anonymous",
        Oid: null,
        Tid: null,
        PreferredUsername: null,
        Scopes: new HashSet<string>(StringComparer.Ordinal),
        Roles: new HashSet<string>(StringComparer.Ordinal));

    public static EntraClaims FromPrincipal(ClaimsPrincipal? principal)
    {
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return Anonymous;
        }

        var sub = principal.FindFirst("sub")?.Value;
        if (string.IsNullOrWhiteSpace(sub))
        {
            return Anonymous;
        }

        var scopes = principal.FindAll("scp")
            .SelectMany(static c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .ToHashSet(StringComparer.Ordinal);

        var roles = principal.FindAll("roles")
            .Select(static c => c.Value.Trim())
            .Where(static value => !string.IsNullOrEmpty(value))
            .ToHashSet(StringComparer.Ordinal);

        return new EntraClaims(
            Sub: sub,
            Oid: principal.FindFirst("oid")?.Value,
            Tid: principal.FindFirst("tid")?.Value,
            PreferredUsername: principal.FindFirst("preferred_username")?.Value,
            Scopes: scopes,
            Roles: roles);
    }
}
