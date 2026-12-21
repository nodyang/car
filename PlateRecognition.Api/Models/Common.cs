using System.Text.Json;
using System.Text.Json.Serialization;

namespace PlateRecognition.Api.Models;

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

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string[]>? Errors { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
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
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType switch
        {
            JsonTokenType.String => reader.GetString(),
            JsonTokenType.Number => reader.TryGetInt64(out var integer)
                ? integer.ToString()
                : reader.GetDouble().ToString(System.Globalization.CultureInfo.InvariantCulture),
            JsonTokenType.True => "true",
            JsonTokenType.False => "false",
            JsonTokenType.Null => null,
            _ => throw new JsonException($"字段应为字符串或数字，实际为 {reader.TokenType}。")
        };
    }

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}
