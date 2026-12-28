using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace EntraMcpStarter.Tests;

internal sealed class TestJwtFactory : IDisposable
{
    public const string TenantId = "11111111-1111-1111-1111-111111111111";
    public const string Audience = "api://22222222-2222-2222-2222-222222222222";
    public const string ClientId = "22222222-2222-2222-2222-222222222222";
    public const string V2Issuer = $"https://login.microsoftonline.com/{TenantId}/v2.0";
    public const string V1Issuer = $"https://sts.windows.net/{TenantId}/";

    private readonly RSA _rsa = RSA.Create(2048);
    private readonly RsaSecurityKey _signingKey;

    public TestJwtFactory(string kid = "kid-primary")
    {
        _signingKey = new RsaSecurityKey(_rsa) { KeyId = kid };
    }

    public RsaSecurityKey PublicKey => new(_rsa.ExportParameters(false)) { KeyId = _signingKey.KeyId };

    public IConfigurationManager<OpenIdConnectConfiguration> CreateConfigurationManager()
    {
        var config = new OpenIdConnectConfiguration
        {
            Issuer = V2Issuer,
        };
        config.SigningKeys.Add(PublicKey);
        return new StaticConfigurationManager<OpenIdConnectConfiguration>(config);
    }

    public string SignToken(
        string sub = "user-sub-123",
        string? oid = "user-oid-456",
        string? tid = TenantId,
        string? preferredUsername = "alice@example.com",
        string issuer = V2Issuer,
        string audience = Audience,
        string? scp = "mcp.invoke",
        IReadOnlyList<string>? roles = null,
        TimeSpan? expiresIn = null)
    {
        var now = DateTime.UtcNow;
        var claims = new Dictionary<string, object>
        {
            ["sub"] = sub,
        };
        if (oid is not null)
        {
            claims["oid"] = oid;
        }

        if (tid is not null)
        {
            claims["tid"] = tid;
        }

        if (preferredUsername is not null)
        {
            claims["preferred_username"] = preferredUsername;
        }

        if (scp is not null)
        {
            claims["scp"] = scp;
        }

        if (roles is not null)
        {
            claims["roles"] = roles;
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Claims = claims,
            NotBefore = now.AddSeconds(-5),
            IssuedAt = now,
            Expires = now.Add(expiresIn ?? TimeSpan.FromHours(1)),
            SigningCredentials = new SigningCredentials(_signingKey, SecurityAlgorithms.RsaSha256),
        };

        var handler = new JsonWebTokenHandler();
        return handler.CreateToken(descriptor);
    }

    public static string CreateUnsignedAlgNoneToken(string sub = "attacker")
    {
        static string Base64Url(string value) =>
            Convert.ToBase64String(Encoding.UTF8.GetBytes(value))
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');

        var header = Base64Url(JsonSerializer.Serialize(new { alg = "none", typ = "JWT" }));
        var payload = Base64Url(JsonSerializer.Serialize(new
        {
            sub,
            iss = V2Issuer,
            aud = Audience,
            exp = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds(),
        }));
        return $"{header}.{payload}.";
    }

    public void Dispose() => _rsa.Dispose();
}
