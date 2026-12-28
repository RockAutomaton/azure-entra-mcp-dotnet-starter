using System.Diagnostics;
using EntraMcpStarter.Auth;

namespace EntraMcpStarter.Audit;

public static class AuditCallToolFilter
{
    public static IMcpRequestFilterBuilder AddAuditCallToolFilter(
        this IMcpRequestFilterBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.AddCallToolFilter(next => async (context, cancellationToken) =>
        {
            var services = context.Services;
            var httpContextAccessor = services?.GetService<IHttpContextAccessor>();
            var auditSink = services?.GetService<IAuditSink>();
            var tokenCounter = services?.GetService<ITokenCounter>() ?? new TokenEstimator();

            var claims = EntraClaims.FromPrincipal(httpContextAccessor?.HttpContext?.User);
            var toolName = context.Params?.Name ?? "unknown";
            var inputTokens = tokenCounter.Count(
                TokenEstimator.SerializeArguments(context.Params?.Arguments));
            var outputTokens = 0;
            var status = "ok";
            string? errorType = null;
            var startTimestamp = Stopwatch.GetTimestamp();

            try
            {
                var result = await next(context, cancellationToken).ConfigureAwait(false);
                outputTokens = tokenCounter.Count(TokenEstimator.SerializeResult(result));
                if (result.IsError == true)
                {
                    status = "error";
                }

                return result;
            }
            catch (Exception ex)
            {
                status = "error";
                errorType = ex.GetType().Name;
                throw;
            }
            finally
            {
                var elapsedMs = Math.Round(
                    Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds,
                    2);
                auditSink?.Write(new AuditEvent
                {
                    Timestamp = DateTimeOffset.UtcNow,
                    UserSub = claims.Sub,
                    UserOid = claims.Oid,
                    TenantId = claims.Tid,
                    ToolName = toolName,
                    LatencyMs = elapsedMs,
                    InputTokens = inputTokens,
                    OutputTokens = outputTokens,
                    TokenCount = inputTokens + outputTokens,
                    Status = status,
                    ErrorType = errorType,
                });
            }
        });
    }
}
