using System.ComponentModel;
using EntraMcpStarter.Auth;
using ModelContextProtocol.Server;

namespace EntraMcpStarter.Tools;

[McpServerToolType]
public sealed class StarterTools(IHttpContextAccessor httpContextAccessor)
{
    [McpServerTool(Name = "whoami")]
    [Description("Return identity claims for the authenticated Entra ID caller.")]
    public WhoAmIResponse WhoAmI()
    {
        var claims = EntraClaims.FromPrincipal(httpContextAccessor.HttpContext?.User);
        return new WhoAmIResponse(
            Sub: claims.Sub,
            Oid: claims.Oid,
            Tid: claims.Tid,
            PreferredUsername: claims.PreferredUsername,
            Scopes: [.. claims.Scopes.Order(StringComparer.Ordinal)],
            Roles: [.. claims.Roles.Order(StringComparer.Ordinal)]);
    }

    [McpServerTool(Name = "echo")]
    [Description("Echo the supplied message back to the caller.")]
    public static string Echo([Description("Message text to echo back.")] string message) => message;
}

public sealed record WhoAmIResponse(
    string Sub,
    string? Oid,
    string? Tid,
    string? PreferredUsername,
    IReadOnlyList<string> Scopes,
    IReadOnlyList<string> Roles);
