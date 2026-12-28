using System.Text.RegularExpressions;

namespace EntraMcpStarter.Configuration;

public sealed partial class EntraMcpOptions
{
    public const string DefaultServiceName = "entra-mcp-dotnet";
    public const string DefaultHost = "0.0.0.0";
    public const int DefaultPort = 8000;
    public const int DefaultJwtLeewaySeconds = 30;

    public string ServiceName { get; init; } = DefaultServiceName;
    public string Host { get; init; } = DefaultHost;
    public int Port { get; init; } = DefaultPort;
    public LogLevel LogLevel { get; init; } = LogLevel.Information;

    public string EntraTenantId { get; init; } = string.Empty;
    public string EntraAudience { get; init; } = string.Empty;
    public bool EntraAllowV1Issuer { get; init; }
    public string? EntraIssuer { get; init; }
    public string? EntraJwksUri { get; init; }
    public string EntraRequiredScopes { get; init; } = string.Empty;
    public string EntraRequiredRoles { get; init; } = string.Empty;
    public int JwtLeewaySeconds { get; init; } = DefaultJwtLeewaySeconds;

    public IReadOnlyList<string> Audiences => ParseTokenList(EntraAudience);

    public IReadOnlyList<string> EffectiveIssuers
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(EntraIssuer))
            {
                var parsed = ParseTokenList(EntraIssuer);
                if (parsed.Length > 0)
                {
                    return parsed;
                }
            }

            var v2Issuer = $"https://login.microsoftonline.com/{EntraTenantId}/v2.0";
            if (EntraAllowV1Issuer)
            {
                var v1Issuer = $"https://sts.windows.net/{EntraTenantId}/";
                return [v2Issuer, v1Issuer];
            }

            return [v2Issuer];
        }
    }

    public string EffectiveMetadataAddress =>
        !string.IsNullOrWhiteSpace(EntraJwksUri) &&
        EntraJwksUri.Contains("openid-configuration", StringComparison.OrdinalIgnoreCase)
            ? EntraJwksUri
            : $"https://login.microsoftonline.com/{EntraTenantId}/v2.0/.well-known/openid-configuration";

    public IReadOnlySet<string> RequiredScopes =>
        ParseTokenList(EntraRequiredScopes).ToHashSet(StringComparer.Ordinal);

    public IReadOnlySet<string> RequiredRoles =>
        ParseTokenList(EntraRequiredRoles).ToHashSet(StringComparer.Ordinal);

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(EntraTenantId))
        {
            throw new InvalidOperationException("ENTRA_TENANT_ID must be configured.");
        }

        if (Audiences.Count == 0)
        {
            throw new InvalidOperationException("ENTRA_AUDIENCE must be configured.");
        }

        if (Port is < 1 or > 65535)
        {
            throw new InvalidOperationException("PORT must be between 1 and 65535.");
        }

        if (JwtLeewaySeconds < 0)
        {
            throw new InvalidOperationException("JWT_LEEWAY_SECONDS must be non-negative.");
        }
    }

    public static EntraMcpOptions FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var portRaw = configuration["PORT"];
        var port = int.TryParse(portRaw, out var parsedPort) ? parsedPort : DefaultPort;

        var leewayRaw = configuration["JWT_LEEWAY_SECONDS"];
        var leeway = int.TryParse(leewayRaw, out var parsedLeeway)
            ? parsedLeeway
            : DefaultJwtLeewaySeconds;

        var allowV1Raw = configuration["ENTRA_ALLOW_V1_ISSUER"];
        var allowV1 = bool.TryParse(allowV1Raw, out var parsedAllowV1) && parsedAllowV1;

        var serviceName = configuration["SERVICE_NAME"];
        var host = configuration["HOST"];

        return new EntraMcpOptions
        {
            ServiceName = string.IsNullOrWhiteSpace(serviceName) ? DefaultServiceName : serviceName,
            Host = string.IsNullOrWhiteSpace(host) ? DefaultHost : host,
            Port = port,
            LogLevel = ParseLogLevel(configuration["LOG_LEVEL"]),
            EntraTenantId = configuration["ENTRA_TENANT_ID"] ?? string.Empty,
            EntraAudience = configuration["ENTRA_AUDIENCE"] ?? string.Empty,
            EntraAllowV1Issuer = allowV1,
            EntraIssuer = configuration["ENTRA_ISSUER"],
            EntraJwksUri = configuration["ENTRA_JWKS_URI"],
            EntraRequiredScopes = configuration["ENTRA_REQUIRED_SCOPES"] ?? string.Empty,
            EntraRequiredRoles = configuration["ENTRA_REQUIRED_ROLES"] ?? string.Empty,
            JwtLeewaySeconds = leeway,
        };
    }

    private static LogLevel ParseLogLevel(string? raw) =>
        raw?.Trim().ToUpperInvariant() switch
        {
            "TRACE" => LogLevel.Trace,
            "DEBUG" => LogLevel.Debug,
            "WARNING" or "WARN" => LogLevel.Warning,
            "ERROR" => LogLevel.Error,
            "CRITICAL" => LogLevel.Critical,
            _ => LogLevel.Information,
        };

    private static string[] ParseTokenList(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return [];
        }

        return TokenSplitRegex()
            .Split(raw.Trim())
            .Where(static item => !string.IsNullOrWhiteSpace(item))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    [GeneratedRegex(@"[,\s]+")]
    private static partial Regex TokenSplitRegex();
}
