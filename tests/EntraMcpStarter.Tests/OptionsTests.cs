using EntraMcpStarter.Configuration;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace EntraMcpStarter.Tests;

public sealed class OptionsTests
{
    [Fact]
    public void FromConfiguration_ParsesMultiAudienceAndScopes()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["SERVICE_NAME"] = "custom-mcp",
                ["PORT"] = "9000",
                ["LOG_LEVEL"] = "DEBUG",
                ["ENTRA_TENANT_ID"] = TestJwtFactory.TenantId,
                ["ENTRA_AUDIENCE"] = $"{TestJwtFactory.Audience}, {TestJwtFactory.ClientId}",
                ["ENTRA_REQUIRED_SCOPES"] = "mcp.invoke, mcp.read",
                ["ENTRA_REQUIRED_ROLES"] = "Mcp.User Mcp.Admin",
                ["ENTRA_ALLOW_V1_ISSUER"] = "true",
            })
            .Build();

        var options = EntraMcpOptions.FromConfiguration(config);
        options.Validate();

        Assert.Equal("custom-mcp", options.ServiceName);
        Assert.Equal(9000, options.Port);
        Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Debug, options.LogLevel);
        Assert.Equal([TestJwtFactory.Audience, TestJwtFactory.ClientId], options.Audiences);
        Assert.Equal([TestJwtFactory.V2Issuer, TestJwtFactory.V1Issuer], options.EffectiveIssuers);
        Assert.True(options.RequiredScopes.SetEquals(["mcp.invoke", "mcp.read"]));
        Assert.True(options.RequiredRoles.SetEquals(["Mcp.User", "Mcp.Admin"]));
    }

    [Fact]
    public void Validate_ThrowsWhenRequiredFieldsMissing()
    {
        var missingTenant = new EntraMcpOptions { EntraAudience = TestJwtFactory.Audience };
        Assert.Throws<InvalidOperationException>(missingTenant.Validate);

        var missingAudience = new EntraMcpOptions { EntraTenantId = TestJwtFactory.TenantId };
        Assert.Throws<InvalidOperationException>(missingAudience.Validate);
    }

    [Fact]
    public void EffectiveIssuers_DefaultsToV2Only()
    {
        var options = new EntraMcpOptions
        {
            EntraTenantId = TestJwtFactory.TenantId,
            EntraAudience = TestJwtFactory.Audience,
        };

        Assert.Equal([TestJwtFactory.V2Issuer], options.EffectiveIssuers);
    }
}
