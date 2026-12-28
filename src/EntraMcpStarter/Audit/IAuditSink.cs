using System.Text.Json;

namespace EntraMcpStarter.Audit;

public interface IAuditSink
{
    void Write(AuditEvent auditEvent);
}

public sealed class StdoutJsonAuditSink(TextWriter? output = null) : IAuditSink
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = false,
    };

    private readonly TextWriter _output = output ?? Console.Out;
    private readonly Lock _writeLock = new();

    public void Write(AuditEvent auditEvent)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);

        var line = JsonSerializer.Serialize(auditEvent, SerializerOptions);
        lock (_writeLock)
        {
            _output.WriteLine(line);
        }
    }
}
