using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using EntraMcpStarter.Audit;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace EntraMcpStarter.Tests;

internal sealed class CapturingAuditSink : IAuditSink
{
    public ConcurrentQueue<AuditEvent> Events { get; } = new();

    public void Write(AuditEvent auditEvent) => Events.Enqueue(auditEvent);
}

internal sealed class McpAppFactory(
    TestJwtFactory jwtFactory,
    string audience = $"{TestJwtFactory.Audience},{TestJwtFactory.ClientId}",
    string requiredScopes = "mcp.invoke",
    string requiredRoles = "",
    bool allowV1Issuer = false) : WebApplicationFactory<Program>
{
    public CapturingAuditSink AuditSink { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("SERVICE_NAME", "entra-mcp-test");
        builder.UseSetting("ENTRA_TENANT_ID", TestJwtFactory.TenantId);
        builder.UseSetting("ENTRA_AUDIENCE", audience);
        builder.UseSetting("ENTRA_REQUIRED_SCOPES", requiredScopes);
        builder.UseSetting("ENTRA_REQUIRED_ROLES", requiredRoles);
        builder.UseSetting("ENTRA_ALLOW_V1_ISSUER", allowV1Issuer ? "true" : "false");
        builder.UseSetting("JWT_LEEWAY_SECONDS", "0");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IAuditSink>();
            services.AddSingleton<IAuditSink>(AuditSink);
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                options.ConfigurationManager = jwtFactory.CreateConfigurationManager();
            });
        });
    }
}

public sealed class AuthAndServerTests : IDisposable
{
    private readonly TestJwtFactory _jwt = new();

    public void Dispose() => _jwt.Dispose();

    private static HttpRequestMessage CreateMcpRequest(object body, string? bearerToken = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        if (bearerToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        }

        return request;
    }

    private static async Task<JsonDocument> ParseMcpJsonAsync(HttpResponseMessage response)
    {
        var contentType = response.Content.Headers.ContentType?.MediaType;
        var text = await response.Content.ReadAsStringAsync();

        if (string.Equals(contentType, "text/event-stream", StringComparison.OrdinalIgnoreCase))
        {
            var dataLine = text
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .FirstOrDefault(static line => line.StartsWith("data:", StringComparison.Ordinal));
            Assert.NotNull(dataLine);
            return JsonDocument.Parse(dataLine["data:".Length..].Trim());
        }

        return JsonDocument.Parse(text);
    }

    [Fact]
    public async Task Healthz_IsAnonymousAndReturnsNoStoreJson()
    {
        await using var factory = new McpAppFactory(_jwt);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/healthz");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("ok", doc.RootElement.GetProperty("status").GetString());
        Assert.Equal("entra-mcp-test", doc.RootElement.GetProperty("service").GetString());
    }

    [Fact]
    public async Task Mcp_RejectsMissingAndInvalidTokensWith401()
    {
        await using var factory = new McpAppFactory(_jwt);
        using var client = factory.CreateClient();

        using var missingAuth = await client.SendAsync(CreateMcpRequest(new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "tools/list",
            @params = new { },
        }));
        Assert.Equal(HttpStatusCode.Unauthorized, missingAuth.StatusCode);
        Assert.Contains("Bearer", missingAuth.Headers.WwwAuthenticate.ToString(), StringComparison.Ordinal);

        var expired = _jwt.SignToken(expiresIn: TimeSpan.FromMinutes(-5));
        using var wrongAud = await client.SendAsync(CreateMcpRequest(
            new { jsonrpc = "2.0", id = 2, method = "tools/list", @params = new { } },
            _jwt.SignToken(audience: "api://wrong")));
        using var expiredResp = await client.SendAsync(CreateMcpRequest(
            new { jsonrpc = "2.0", id = 3, method = "tools/list", @params = new { } },
            expired));
        using var wrongIss = await client.SendAsync(CreateMcpRequest(
            new { jsonrpc = "2.0", id = 4, method = "tools/list", @params = new { } },
            _jwt.SignToken(issuer: "https://login.microsoftonline.com/other/v2.0")));
        using var algNone = await client.SendAsync(CreateMcpRequest(
            new { jsonrpc = "2.0", id = 5, method = "tools/list", @params = new { } },
            TestJwtFactory.CreateUnsignedAlgNoneToken()));

        using var attacker = new TestJwtFactory("kid-primary");
        using var badSig = await client.SendAsync(CreateMcpRequest(
            new { jsonrpc = "2.0", id = 6, method = "tools/list", @params = new { } },
            attacker.SignToken()));

        Assert.Equal(HttpStatusCode.Unauthorized, wrongAud.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, expiredResp.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongIss.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, algNone.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, badSig.StatusCode);
    }

    [Fact]
    public async Task Mcp_RejectsMissingScopeOrRoleWith403()
    {
        await using var factory = new McpAppFactory(_jwt, requiredScopes: "mcp.admin", requiredRoles: "Mcp.Admin");
        using var client = factory.CreateClient();

        var token = _jwt.SignToken(scp: "mcp.invoke", roles: ["Mcp.Reader"]);
        using var response = await client.SendAsync(CreateMcpRequest(
            new { jsonrpc = "2.0", id = 1, method = "tools/list", @params = new { } },
            token));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Mcp_FullHandshakeAndToolCallsEmitAuditEvents()
    {
        await using var factory = new McpAppFactory(_jwt);
        using var client = factory.CreateClient();

        var token = _jwt.SignToken(
            sub: "entra-sub-42",
            oid: "entra-oid-99",
            preferredUsername: "dev@example.com",
            audience: TestJwtFactory.ClientId,
            scp: "mcp.invoke",
            roles: ["Mcp.User"]);

        using var initResp = await client.SendAsync(CreateMcpRequest(new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "initialize",
            @params = new
            {
                protocolVersion = "2025-03-26",
                capabilities = new { },
                clientInfo = new { name = "xunit", version = "1.0.0" },
            },
        }, token));
        Assert.Equal(HttpStatusCode.OK, initResp.StatusCode);
        using var initJson = await ParseMcpJsonAsync(initResp);
        Assert.Equal("entra-mcp-test", initJson.RootElement.GetProperty("result").GetProperty("serverInfo").GetProperty("name").GetString());

        using var notifResp = await client.SendAsync(CreateMcpRequest(new
        {
            jsonrpc = "2.0",
            method = "notifications/initialized",
        }, token));
        Assert.True(notifResp.StatusCode is HttpStatusCode.OK or HttpStatusCode.Accepted);

        using var listResp = await client.SendAsync(CreateMcpRequest(new
        {
            jsonrpc = "2.0",
            id = 2,
            method = "tools/list",
            @params = new { },
        }, token));
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
        using var listJson = await ParseMcpJsonAsync(listResp);
        var toolNames = listJson.RootElement
            .GetProperty("result")
            .GetProperty("tools")
            .EnumerateArray()
            .Select(static t => t.GetProperty("name").GetString())
            .ToHashSet(StringComparer.Ordinal);
        Assert.Contains("whoami", toolNames);
        Assert.Contains("echo", toolNames);

        using var whoamiResp = await client.SendAsync(CreateMcpRequest(new
        {
            jsonrpc = "2.0",
            id = 3,
            method = "tools/call",
            @params = new { name = "whoami", arguments = new { } },
        }, token));
        Assert.Equal(HttpStatusCode.OK, whoamiResp.StatusCode);
        using var whoamiJson = await ParseMcpJsonAsync(whoamiResp);
        var whoamiText = whoamiJson.RootElement.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString();
        Assert.NotNull(whoamiText);
        Assert.Contains("entra-sub-42", whoamiText, StringComparison.Ordinal);
        Assert.Contains("dev@example.com", whoamiText, StringComparison.Ordinal);

        using var echoResp = await client.SendAsync(CreateMcpRequest(new
        {
            jsonrpc = "2.0",
            id = 4,
            method = "tools/call",
            @params = new { name = "echo", arguments = new { message = "ping-dotnet" } },
        }, token));
        Assert.Equal(HttpStatusCode.OK, echoResp.StatusCode);
        using var echoJson = await ParseMcpJsonAsync(echoResp);
        Assert.Equal("ping-dotnet", echoJson.RootElement.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString());

        var events = factory.AuditSink.Events.ToArray();
        Assert.Equal(2, events.Length);
        Assert.Equal("whoami", events[0].ToolName);
        Assert.Equal("entra-sub-42", events[0].UserSub);
        Assert.True(events[0].LatencyMs >= 0);
        Assert.True(events[0].TokenCount > 0);
        Assert.Equal("ok", events[0].Status);

        Assert.Equal("echo", events[1].ToolName);
        Assert.Equal("entra-sub-42", events[1].UserSub);
        Assert.True(events[1].LatencyMs >= 0);
        Assert.True(events[1].TokenCount > 0);
        Assert.Equal("ok", events[1].Status);
    }

    [Fact]
    public async Task Mcp_V1IssuerToggleControlsV1TokenAcceptance()
    {
        var v1Token = _jwt.SignToken(issuer: TestJwtFactory.V1Issuer);

        await using (var strictFactory = new McpAppFactory(_jwt, allowV1Issuer: false))
        {
            using var client = strictFactory.CreateClient();
            using var resp = await client.SendAsync(CreateMcpRequest(
                new { jsonrpc = "2.0", id = 1, method = "tools/list", @params = new { } },
                v1Token));
            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        }

        await using (var compatFactory = new McpAppFactory(_jwt, allowV1Issuer: true))
        {
            using var client = compatFactory.CreateClient();
            using var resp = await client.SendAsync(CreateMcpRequest(
                new { jsonrpc = "2.0", id = 1, method = "tools/list", @params = new { } },
                v1Token));
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        }
    }
}
