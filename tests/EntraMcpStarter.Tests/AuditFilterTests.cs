using System.Globalization;
using System.Text.Json;
using EntraMcpStarter.Audit;
using Xunit;

namespace EntraMcpStarter.Tests;

public sealed class AuditFilterTests
{
    [Fact]
    public void TokenEstimator_MatchesExpectedFormula()
    {
        var estimator = new TokenEstimator();
        Assert.Equal(0, estimator.Count(string.Empty));
        Assert.Equal(1, estimator.Count("a"));
        Assert.Equal(1, estimator.Count("abcd"));
        Assert.Equal(2, estimator.Count("abcde"));
    }

    [Fact]
    public void StdoutJsonAuditSink_WritesCompactSingleLineJson()
    {
        using var writer = new StringWriter();
        var sink = new StdoutJsonAuditSink(writer);

        sink.Write(new AuditEvent
        {
            Timestamp = DateTimeOffset.Parse("2026-12-28T12:00:00+00:00", CultureInfo.InvariantCulture),
            UserSub = "sub-1",
            UserOid = "oid-1",
            TenantId = TestJwtFactory.TenantId,
            ToolName = "echo",
            LatencyMs = 1.25,
            InputTokens = 4,
            OutputTokens = 3,
            TokenCount = 7,
            Status = "ok",
        });

        var line = writer.ToString().Trim();
        Assert.DoesNotContain('\n', line);

        using var doc = JsonDocument.Parse(line);
        var root = doc.RootElement;
        Assert.Equal("mcp.tool_call", root.GetProperty("event").GetString());
        Assert.Equal("sub-1", root.GetProperty("user_sub").GetString());
        Assert.Equal("echo", root.GetProperty("tool_name").GetString());
        Assert.Equal(1.25, root.GetProperty("latency_ms").GetDouble());
        Assert.Equal(7, root.GetProperty("token_count").GetInt32());
        Assert.Equal("ok", root.GetProperty("status").GetString());
        Assert.False(root.TryGetProperty("error_type", out _));
    }
}
