using System.Text.Json;
using ModelContextProtocol.Protocol;

namespace EntraMcpStarter.Audit;

public interface ITokenCounter
{
    int Count(string text);
}

public sealed class TokenEstimator : ITokenCounter
{
    public int Count(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        return Math.Max(1, (int)Math.Ceiling(text.Length / 4.0));
    }

    public static string SerializeArguments(IDictionary<string, JsonElement>? arguments)
    {
        if (arguments is null || arguments.Count == 0)
        {
            return string.Empty;
        }

        return JsonSerializer.Serialize(arguments);
    }

    public static string SerializeResult(CallToolResult? result)
    {
        if (result is null)
        {
            return string.Empty;
        }

        var parts = new List<string>();
        foreach (var block in result.Content)
        {
            if (block is TextContentBlock textBlock)
            {
                parts.Add(textBlock.Text);
            }
            else
            {
                parts.Add(JsonSerializer.Serialize(block));
            }
        }

        if (parts.Count == 0 && result.StructuredContent is JsonElement structured)
        {
            parts.Add(structured.GetRawText());
        }

        return string.Join('\n', parts);
    }
}
