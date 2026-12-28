using Microsoft.AspNetCore.Authorization;

namespace EntraMcpStarter.Auth;

public sealed record EntraScopeRoleRequirement(
    IReadOnlySet<string> RequiredScopes,
    IReadOnlySet<string> RequiredRoles) : IAuthorizationRequirement;

public sealed class EntraScopeRoleAuthorizationHandler
    : AuthorizationHandler<EntraScopeRoleRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        EntraScopeRoleRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(requirement);

        if (context.User.Identity?.IsAuthenticated != true)
        {
            return Task.CompletedTask;
        }

        var claims = EntraClaims.FromPrincipal(context.User);
        if (claims == EntraClaims.Anonymous)
        {
            return Task.CompletedTask;
        }

        if (requirement.RequiredScopes.Count > 0 &&
            !requirement.RequiredScopes.IsSubsetOf(claims.Scopes))
        {
            return Task.CompletedTask;
        }

        if (requirement.RequiredRoles.Count > 0 &&
            !requirement.RequiredRoles.IsSubsetOf(claims.Roles))
        {
            return Task.CompletedTask;
        }

        context.Succeed(requirement);
        return Task.CompletedTask;
    }
}
