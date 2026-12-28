FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

# Restore dependencies first for better layer caching
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/EntraMcpStarter/EntraMcpStarter.csproj src/EntraMcpStarter/
RUN dotnet restore src/EntraMcpStarter/EntraMcpStarter.csproj

# Copy source and publish self-contained app output (framework-dependent)
COPY src/EntraMcpStarter/ src/EntraMcpStarter/
RUN dotnet publish src/EntraMcpStarter/EntraMcpStarter.csproj \
    -c Release \
    --no-restore \
    -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime

LABEL org.opencontainers.image.title="entra-mcp-dotnet-starter" \
      org.opencontainers.image.description="Minimal containerised ASP.NET Core MCP server (.NET 10) secured with Microsoft Entra ID" \
      org.opencontainers.image.source="https://github.com/RockAutomaton/azure-entra-mcp-dotnet-starter" \
      org.opencontainers.image.licenses="MIT"

WORKDIR /app

COPY --from=build /app/publish ./

USER $APP_UID

EXPOSE 8000

HEALTHCHECK --interval=30s --timeout=3s --start-period=5s --retries=3 \
    CMD ["dotnet", "/app/EntraMcpStarter.dll", "--healthcheck"]

ENTRYPOINT ["dotnet", "/app/EntraMcpStarter.dll"]
