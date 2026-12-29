# azure-entra-mcp-dotnet-starter

A minimal, production-ready containerised **ASP.NET Core MCP server (.NET 10 LTS)** secured with Microsoft Entra ID, structured JSON audit logging, a `/healthz` probe endpoint, and strict Azure Container Apps Bicep infrastructure.

Sister repository (Python/FastMCP): [azure-entra-fastmcp-starter](https://github.com/RockAutomaton/azure-entra-fastmcp-starter).

## Highlights

- **Official MCP C# SDK**: Built on `ModelContextProtocol.AspNetCore` (`2.5.0`) with stateless Streamable HTTP transport mapped at `/mcp`.
- **Microsoft Entra ID JWT authentication**: ASP.NET Core `JwtBearer` enforcing `RS256` via OIDC discovery/JWKS, multi-audience support, optional v1.0 issuer compatibility, `sub` claim enforcement, and custom `scp`/`roles` authorization policy (`401`/`403` JSON responses).
- **Structured JSON audit logging**: `AddCallToolFilter` pipeline interceptor emitting compact single-line JSON to stdout (`timestamp`, `event`, `user_sub`, `user_oid`, `tenant_id`, `tool_name`, `latency_ms`, `input_tokens`, `output_tokens`, `token_count`, `status`, and optional `error_type`).
- **Unauthenticated `/healthz` endpoint**: Returns `{"status":"ok","service":"...","version":"0.1.0"}` with `Cache-Control: no-store`, wired to both Docker `HEALTHCHECK` (via `--healthcheck`) and Azure Container Apps probes.
- **Production container**: Multi-stage `sdk:10.0` → `aspnet:10.0` `Dockerfile` (classic-builder and BuildKit compatible for `az acr build`), running as non-root `$APP_UID` (`1654`), honoring `HOST`, `PORT`, and `LOG_LEVEL` dynamically.
- **Azure Container Apps Bicep**: Strict `infra/main.bicep` (2025 GA API versions) with Log Analytics workspace, HTTPS-only ingress, HTTP concurrency autoscaling, optional `AcrPull` role assignment (`infra/modules/acr-pull-role.bicep`), and optional existing User-Assigned Managed Identity reuse.
- **Modern .NET toolchain**: `global.json`, `EntraMcpStarter.slnx`, Central Package Management (`Directory.Packages.props`), `AnalysisLevel=latest-recommended`, `TreatWarningsAsErrors=true`, `EnforceCodeStyleInBuild=true`, `dotnet format`, xUnit integration tests, and GitHub Actions CI.

## Architecture

```mermaid
flowchart LR
    Client["MCP Client (Bearer JWT)"] -->|"HTTPS /mcp"| Ingress["ACA Envoy Ingress"]
    Probe["ACA Health Probes"] -->|"HTTP /healthz"| App
    Ingress -->|"X-Forwarded-*"| Auth["ASP.NET Core JwtBearer + Policy"]
    Auth -.->|"OIDC / JWKS (cached)"| Entra["Microsoft Entra ID"]
    Auth -->|"AllowAnonymous /healthz"| App["MCP Streamable HTTP (/mcp)"]
    Auth -->|"EntraClaims"| Audit["AuditCallToolFilter"]
    Audit --> App
    Audit -->|"single-line JSON stdout"| LAW["Log Analytics Workspace"]
```

## Project Structure

```text
.
├── .github/workflows/ci.yml                  # .NET 10, Bicep, and Docker CI
├── Directory.Build.props                     # TargetFramework, nullable, strict analyzers
├── Directory.Packages.props                  # Central Package Management
├── Dockerfile                                # Multi-stage .NET 10 (non-root, ACR-compatible)
├── EntraMcpStarter.slnx                      # .NET 10 XML solution file
├── global.json                               # Pinned .NET 10 SDK
├── infra/
│   ├── bicepconfig.json                      # Strict Bicep linter rules
│   ├── main.bicep                            # ACA + Environment + Log Analytics + Identity
│   ├── main.bicepparam                       # Example deployment parameters
│   └── modules/acr-pull-role.bicep           # Optional AcrPull role assignment module
├── scripts/check.sh                          # Local format, build, test, and Bicep checks
├── src/EntraMcpStarter/
│   ├── Audit/                                # AuditEvent, IAuditSink, TokenEstimator, CallTool filter
│   ├── Auth/                                 # EntraClaims, scope/role handler, JwtBearer setup
│   ├── Configuration/EntraMcpOptions.cs      # Strongly-typed env var configuration
│   ├── Tools/StarterTools.cs                 # Starter tools: whoami, echo
│   └── Program.cs                            # Host setup, /healthz, /mcp, --healthcheck
└── tests/EntraMcpStarter.Tests/              # Options, audit, JWT, and full MCP handshake tests
```

## Entra ID App Registration Checklist

1. Create an **App Registration** in Microsoft Entra ID.
2. Expose an API and set an **Application ID URI** (e.g. `api://<client-id>`).
3. Add a delegated scope (e.g. `mcp.invoke`) and/or app roles (e.g. `Mcp.User`).
4. In the App Registration **Manifest**, set `"requestedAccessTokenVersion": 2` so Entra issues v2.0 access tokens (`https://login.microsoftonline.com/<tenant-id>/v2.0`).
   - If you must accept legacy v1.0 access tokens (`https://sts.windows.net/<tenant-id>/`), set `ENTRA_ALLOW_V1_ISSUER=true`.
5. This starter validates pre-acquired `Authorization: Bearer <jwt>` tokens; it does not implement interactive OAuth discovery (`/.well-known/oauth-protected-resource`).

## Configuration

| Variable | Default | Description |
| --- | --- | --- |
| `SERVICE_NAME` | `entra-mcp-dotnet` | Service name reported by `/healthz` and MCP `serverInfo` |
| `HOST` | `0.0.0.0` | Bind host for Kestrel |
| `PORT` | `8000` | Bind port (honored by local runs, `Dockerfile`, and `--healthcheck`) |
| `LOG_LEVEL` | `INFO` | Logging level (`TRACE`, `DEBUG`, `INFO`, `WARN`, `ERROR`, `CRITICAL`) |
| `ENTRA_TENANT_ID` | *(required)* | Entra ID tenant GUID |
| `ENTRA_AUDIENCE` | *(required)* | Expected `aud` claim (single or comma-/whitespace-separated) |
| `ENTRA_ALLOW_V1_ISSUER` | `false` | Also accept Entra v1.0 `sts.windows.net` issuer |
| `ENTRA_ISSUER` | *(derived)* | Explicit issuer override(s) (comma-/whitespace-separated) |
| `ENTRA_JWKS_URI` | *(derived)* | Explicit OpenID configuration metadata URL override |
| `ENTRA_REQUIRED_SCOPES` | `""` | Optional required delegated scopes (`scp` claim) |
| `ENTRA_REQUIRED_ROLES` | `""` | Optional required app roles (`roles` claim) |
| `JWT_LEEWAY_SECONDS` | `30` | Clock-skew leeway in seconds |

## Quickstart

```bash
cp .env.example .env
set -a && source .env && set +a
dotnet run --project src/EntraMcpStarter
```

Endpoints:

- `GET /healthz` — unauthenticated health probe
- `POST /mcp` — Streamable HTTP MCP endpoint requiring `Authorization: Bearer <entra-jwt>`

Starter tools:

- `whoami` — returns validated Entra caller claims (`sub`, `oid`, `tid`, `preferred_username`, `scopes`, `roles`)
- `echo` — echoes the provided `message` string

## Local Checks

```bash
dotnet restore EntraMcpStarter.slnx
./scripts/check.sh
```

Runs `dotnet format --verify-no-changes`, `dotnet build -c Release`, `dotnet test -c Release --collect:"XPlat Code Coverage"`, and `az bicep lint`/`build`/`build-params`.

## Docker

```bash
docker build -t entra-mcp-dotnet-starter:local .
docker run --rm -p 8000:8000 --env-file .env entra-mcp-dotnet-starter:local
```

Custom port override (works automatically with `--healthcheck`):

```bash
docker run --rm -e PORT=9000 -p 9000:9000 --env-file .env entra-mcp-dotnet-starter:local
```

## Deploy to Azure Container Apps

Copy `infra/main.bicepparam` to a git-ignored file (e.g. `infra/dev.local.bicepparam`) and fill in your values.

### Option A: Build with ACR Tasks & auto-assign `AcrPull`

```bash
az acr build --registry <acr-name> --image entra-mcp-dotnet-starter:0.1.0 --platform linux/amd64 .

az deployment group create \
  --resource-group rg-entra-mcp-dotnet \
  --template-file infra/main.bicep \
  --parameters infra/dev.local.bicepparam
```

### Option B: Reuse an existing pre-authorized Managed Identity

Set `existingManagedIdentityId = '/subscriptions/.../userAssignedIdentities/...'` and `containerRegistryServer = '<acr-name>.azurecr.io'` (leave `containerRegistryName = ''`).

## Query Audit Logs (Log Analytics KQL)

```kusto
ContainerAppConsoleLogs_CL
| where Log_s has '"event":"mcp.tool_call"'
| extend audit = parse_json(Log_s)
| project
    TimeGenerated,
    user_sub = tostring(audit.user_sub),
    tool_name = tostring(audit.tool_name),
    latency_ms = todouble(audit.latency_ms),
    token_count = toint(audit.token_count),
    status = tostring(audit.status),
    error_type = tostring(audit.error_type)
| order by TimeGenerated desc
```

## Notes

- Token counts use a deterministic zero-network estimator (~4 chars/token) behind `ITokenCounter`; replace `TokenEstimator` in DI if you need exact model tokenization.
- License: MIT

## Need This Deployed in Your Azure Tenant?

I build and ship production Entra-secured MCP servers in .NET or Python via **Rock Automaton** — [see fixed-fee sprints & interactive demo →](https://yellow-water-08d0f590f.5.azurestaticapps.net/#services)
