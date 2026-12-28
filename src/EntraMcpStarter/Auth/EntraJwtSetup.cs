using EntraMcpStarter.Configuration;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

namespace EntraMcpStarter.Auth;

public static class EntraJwtSetup
{
    public const string PolicyName = "EntraMcpPolicy";

    public static IServiceCollection AddEntraJwtAuth(
        this IServiceCollection services,
        EntraMcpOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(jwt =>
            {
                jwt.MapInboundClaims = false;
                jwt.MetadataAddress = options.EffectiveMetadataAddress;
                jwt.RequireHttpsMetadata = options.EffectiveMetadataAddress.StartsWith(
                    "https://",
                    StringComparison.OrdinalIgnoreCase);

                jwt.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                    ValidateIssuer = true,
                    ValidIssuers = options.EffectiveIssuers,
                    ValidateAudience = true,
                    ValidAudiences = options.Audiences,
                    ValidateIssuerSigningKey = true,
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    RequireSignedTokens = true,
                    ClockSkew = TimeSpan.FromSeconds(options.JwtLeewaySeconds),
                    NameClaimType = "sub",
                    RoleClaimType = "roles",
                };

                jwt.Events = new JwtBearerEvents
                {
                    OnTokenValidated = context =>
                    {
                        var sub = context.Principal?.FindFirst("sub")?.Value;
                        if (string.IsNullOrWhiteSpace(sub))
                        {
                            context.Fail("Token missing subject claim");
                        }

                        return Task.CompletedTask;
                    },
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();
                        if (context.Response.HasStarted)
                        {
                            return;
                        }

                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        context.Response.Headers.WWWAuthenticate = "Bearer";
                        await context.Response.WriteAsJsonAsync(new
                        {
                            error = "unauthorized",
                            detail = "Missing or invalid bearer token",
                        }, context.HttpContext.RequestAborted);
                    },
                    OnForbidden = async context =>
                    {
                        if (context.Response.HasStarted)
                        {
                            return;
                        }

                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        await context.Response.WriteAsJsonAsync(new
                        {
                            error = "forbidden",
                            detail = "Token missing required scope or role",
                        }, context.HttpContext.RequestAborted);
                    },
                };
            });

        services.AddSingleton<IAuthorizationHandler, EntraScopeRoleAuthorizationHandler>();
        services.AddAuthorizationBuilder()
            .AddPolicy(PolicyName, policy =>
            {
                policy.RequireAuthenticatedUser();
                policy.AddRequirements(new EntraScopeRoleRequirement(
                    options.RequiredScopes,
                    options.RequiredRoles));
            });

        return services;
    }
}
