using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace PlateRecognition.Api.Services;

/// <summary>协议消息序列化选项与 JSON 节点辅助方法。</summary>
public static class ProtocolJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static JsonObject ToObject(object value)
    {
        var node = JsonSerializer.SerializeToNode(value, Options);
        return node as JsonObject ?? throw new InvalidOperationException("值无法序列化为 JSON 对象。");
    }

    public static JsonObject FromDictionary(IDictionary<string, object?> values)
        => ToObject(values);

    public static JsonElement ToElement(object value)
        => JsonSerializer.SerializeToElement(value, Options);

    public static string Serialize(JsonNode node) => node.ToJsonString(Options);

    public static void ReplaceOrigin(JsonNode? node, string origin)
    {
        if (string.IsNullOrEmpty(origin)) return;
        switch (node)
        {
            case JsonObject obj:
                foreach (var key in obj.Select(kv => kv.Key).ToList())
                {
                    var child = obj[key];
                    if (child is JsonValue value && value.TryGetValue<string>(out var text)
                        && text.Contains("{ORIGIN}", StringComparison.OrdinalIgnoreCase))
                    {
                        obj[key] = text.Replace("{ORIGIN}", origin, StringComparison.OrdinalIgnoreCase);
                    }
                    else
                    {
                        ReplaceOrigin(child, origin);
                    }
                }
                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    var child = array[i];
                    if (child is JsonValue value && value.TryGetValue<string>(out var text)
                        && text.Contains("{ORIGIN}", StringComparison.OrdinalIgnoreCase))
                    {
                        array[i] = text.Replace("{ORIGIN}", origin, StringComparison.OrdinalIgnoreCase);
                    }
                    else
                    {
                        ReplaceOrigin(child, origin);
                    }
                }
                break;
        }
    }
}
