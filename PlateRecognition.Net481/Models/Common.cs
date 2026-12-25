using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PlateRecognition.Net481.Models;

/// <summary>管理接口统一返回结构。code = 0 表示成功。</summary>
public sealed class ApiResult<T>
{
    public int Code { get; set; }
    public string Message { get; set; } = "ok";
    public T? Data { get; set; }

    public static ApiResult<T> Ok(T data, string message = "ok") =>
        new() { Code = 0, Message = message, Data = data };
}

/// <summary>错误返回结构。Code 使用 HTTP 状态码。</summary>
public sealed class ApiError
{
    public int Code { get; set; }
    public string Message { get; set; } = string.Empty;

    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public Dictionary<string, string[]>? Errors { get; set; }

    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public string? TraceId { get; set; }
}

/// <summary>设备推送类接口的通用确认应答。</summary>
public sealed class ProtocolAck
{
    public int Code { get; set; }
    public string Msg { get; set; } = "ok";
}

/// <summary>兼容相机协议中同一字段既可能出现字符串也可能出现数字的情况。</summary>
public sealed class FlexibleStringConverter : JsonConverter<string?>
{
    public override string? ReadJson(JsonReader reader, Type objectType, string? existingValue, bool hasExistingValue, JsonSerializer serializer)
    {
        switch (reader.TokenType)
        {
            case JsonToken.Null:
            case JsonToken.Undefined:
                return null;
            case JsonToken.String:
                return (string?)reader.Value;
            case JsonToken.Integer:
                return Convert.ToString(reader.Value, CultureInfo.InvariantCulture);
            case JsonToken.Float:
                return Convert.ToDouble(reader.Value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
            case JsonToken.Boolean:
                return (bool)reader.Value! ? "true" : "false";
            default:
                throw new JsonSerializationException($"字段应为字符串或数字，实际为 {reader.TokenType}。");
        }
    }

    public override void WriteJson(JsonWriter writer, string? value, JsonSerializer serializer) =>
        writer.WriteValue(value);
}
