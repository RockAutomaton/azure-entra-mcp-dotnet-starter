using EntraMcpStarter.Audit;
using EntraMcpStarter.Auth;
using EntraMcpStarter.Configuration;
using EntraMcpStarter.Tools;
using Microsoft.AspNetCore.HttpOverrides;
using ModelContextProtocol.Protocol;

if (args.Contains("--healthcheck", StringComparer.Ordinal))
{
    var portRaw = Environment.GetEnvironmentVariable("PORT");
    var port = int.TryParse(portRaw, out var parsedPort) ? parsedPort : EntraMcpOptions.DefaultPort;
    using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
    using var response = await client.GetAsync($"http://127.0.0.1:{port}/healthz");
    return response.IsSuccessStatusCode ? 0 : 1;
}

const string AppVersion = "0.1.0";

var builder = WebApplication.CreateBuilder(args);
var options = EntraMcpOptions.FromConfiguration(builder.Configuration);
options.Validate();

builder.Logging.SetMinimumLevel(options.LogLevel);

if (string.IsNullOrWhiteSpace(builder.Configuration["ASPNETCORE_URLS"]))
{
    builder.WebHost.UseUrls($"http://{options.Host}:{options.Port}");
}

builder.Services.Configure<ForwardedHeadersOptions>(forwarded =>
{
    forwarded.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    forwarded.KnownIPNetworks.Clear();
    forwarded.KnownProxies.Clear();
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<ITokenCounter, TokenEstimator>();
builder.Services.AddSingleton<IAuditSink, StdoutJsonAuditSink>();
builder.Services.AddEntraJwtAuth(options);

builder.Services
    .AddMcpServer(server =>
    {
        server.ServerInfo = new Implementation
        {
            Name = options.ServiceName,
            Version = AppVersion,
        };
    })
    .WithHttpTransport(transport =>
    {
        transport.Stateless = true;
    })
    .WithTools<StarterTools>()
    .WithRequestFilters(filters =>
    {
        filters.AddAuditCallToolFilter();
    });

var app = builder.Build();

app.UseForwardedHeaders();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/healthz", (HttpResponse response) =>
{
    response.Headers.CacheControl = "no-store";
    return Results.Json(new
    {
        status = "ok",
        service = options.ServiceName,
        version = AppVersion,
    });
}).AllowAnonymous();

app.MapMcp("/mcp").RequireAuthorization(EntraJwtSetup.PolicyName);

await app.RunAsync();
return 0;

public partial class Program;
