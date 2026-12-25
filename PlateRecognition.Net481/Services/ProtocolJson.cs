using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace PlateRecognition.Net481.Services;

/// <summary>协议消息序列化选项与 JSON 节点辅助方法（Newtonsoft.Json）。</summary>
public static class ProtocolJson
{
    public static JsonSerializerSettings CreateSettings() => new()
    {
        ContractResolver = new DefaultContractResolver
        {
            NamingStrategy = new CamelCaseNamingStrategy
            {
                ProcessDictionaryKeys = false,
                OverrideSpecifiedNames = true
            }
        },
        NullValueHandling = NullValueHandling.Ignore,
        Formatting = Formatting.None,
        DateFormatHandling = DateFormatHandling.IsoDateFormat,
        StringEscapeHandling = StringEscapeHandling.Default,
        Converters = new List<JsonConverter> { new StringEnumConverter() }
    };

    public static JsonSerializer CreateSerializer() => JsonSerializer.Create(CreateSettings());

    public static JObject ToObject(object value)
    {
        if (value is JObject existing) return (JObject)existing.DeepClone();
        var token = JToken.FromObject(value, CreateSerializer());
        return token as JObject ?? throw new InvalidOperationException("值无法序列化为 JSON 对象。");
    }

    public static JToken ToToken(object? value)
    {
        if (value is null) return JValue.CreateNull();
        if (value is JToken token) return token.DeepClone();
        return JToken.FromObject(value, CreateSerializer());
    }

    public static JObject FromDictionary(IDictionary<string, object?> values)
    {
        var obj = new JObject();
        foreach (var pair in values)
            obj[pair.Key] = ToToken(pair.Value);
        return obj;
    }

    public static string Serialize(JToken node) => node.ToString(Formatting.None);

    public static void ReplaceOrigin(JToken? node, string origin)
    {
        if (string.IsNullOrEmpty(origin) || node is null) return;
        switch (node)
        {
            case JObject obj:
                foreach (var property in obj.Properties().ToList())
                {
                    if (property.Value is JValue { Type: JTokenType.String } value)
                    {
                        var text = (string?)value.Value;
                        if (text is not null && text.IndexOf("{ORIGIN}", StringComparison.OrdinalIgnoreCase) >= 0)
                            property.Value = new JValue(text.Replace("{ORIGIN}", origin, StringComparison.OrdinalIgnoreCase));
                    }
                    else
                    {
                        ReplaceOrigin(property.Value, origin);
                    }
                }
                break;
            case JArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    if (array[i] is JValue { Type: JTokenType.String } value)
                    {
                        var text = (string?)value.Value;
                        if (text is not null && text.IndexOf("{ORIGIN}", StringComparison.OrdinalIgnoreCase) >= 0)
                            array[i] = new JValue(text.Replace("{ORIGIN}", origin, StringComparison.OrdinalIgnoreCase));
                    }
                    else
                    {
                        ReplaceOrigin(array[i], origin);
                    }
                }
                break;
        }
    }
}
