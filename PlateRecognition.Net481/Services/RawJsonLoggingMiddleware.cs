using System.Text;
using Microsoft.Owin;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PlateRecognition.Net481.Options;
using Serilog;

namespace PlateRecognition.Net481.Services;

/// <summary>
/// 将设备推送到 /api/push 的 JSON 写入应用日志。
/// 对可解析的 JSON 保留结构、参数名与时间戳原始写法；密码类字段替换为 ***，图片 base64 替换为长度占位符。
/// LogRawRequestBody 开启时，/api/push/plate 额外记录请求绑定前的 JSON（同样先脱敏）。
/// </summary>
public sealed class RawJsonLoggingMiddleware
{
    private static readonly HashSet<string> SensitiveKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "pass_wd", "passwd", "password", "pwd"
    };

    private static readonly HashSet<string> ImageKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "imagefile", "imagefragmentfile", "binimagefile"
    };

    private static readonly Serilog.ILogger Logger = Log.ForContext<RawJsonLoggingMiddleware>();
    private readonly Func<IDictionary<string, object>, Task> _next;
    private readonly ProtocolOptions _options;

    public RawJsonLoggingMiddleware(Func<IDictionary<string, object>, Task> next, ProtocolOptions options)
    {
        _next = next;
        _options = options;
    }

    public async Task Invoke(IDictionary<string, object> environment)
    {
        var context = new OwinContext(environment);
        var isPlate = IsPlateRequest(context.Request);
        var logRawBody = isPlate && _options.LogRawRequestBody;
        var logSanitized = ShouldLog(context.Request);
        if (!logRawBody && !logSanitized)
        {
            await _next(environment);
            return;
        }

        string body;
        byte[] bytes;
        using (var buffer = new MemoryStream())
        {
            await context.Request.Body.CopyToAsync(buffer);
            bytes = buffer.ToArray();
        }
        // HttpListener 的输入流不可回卷：读取后替换为可重复读取的内存流。
        context.Request.Body = new MemoryStream(bytes, writable: false);
        using (var reader = new StreamReader(
                   new MemoryStream(bytes, writable: false),
                   Encoding.UTF8,
                   detectEncodingFromByteOrderMarks: true,
                   bufferSize: 4096,
                   leaveOpen: false))
        {
            body = await reader.ReadToEndAsync();
        }
        var remoteAddress = context.Request.RemoteIpAddress ?? string.Empty;

        if (logRawBody)
        {
            // 排查设备上报格式：保留原始字段顺序与写法，但不把明文口令或大量 base64 写进磁盘。
            Logger.Information(
                "收到 /api/push/plate 原始请求 JSON（已脱敏） contentType={ContentType} chars={CharCount} remote={RemoteAddress} body={SanitizedRequestBody}",
                context.Request.ContentType ?? string.Empty,
                body.Length,
                remoteAddress,
                FormatForLog(body));
        }

        if (logSanitized)
        {
            Logger.Information(
                "设备原始 JSON path={Path} remote={RemoteAddress} body={RawJson}",
                context.Request.Path.Value,
                remoteAddress,
                FormatForLog(body));
        }

        await _next(environment);
    }

    private static bool IsPlateRequest(IOwinRequest request)
        => string.Equals(request.Method, "POST", StringComparison.OrdinalIgnoreCase)
           && request.Path.Value is { } path
           && string.Equals(path.TrimEnd('/'), "/api/push/plate", StringComparison.OrdinalIgnoreCase);

    private bool ShouldLog(IOwinRequest request)
    {
        if (!_options.LogRawJson || !string.Equals(request.Method, "POST", StringComparison.OrdinalIgnoreCase))
            return false;
        if (request.Path.Value is not { } path
            || !path.StartsWith("/api/push", StringComparison.OrdinalIgnoreCase)
            || (path.Length > "/api/push".Length && path["/api/push".Length] != '/'))
            return false;

        var contentType = request.ContentType;
        return contentType is not null
            && (contentType.StartsWith("application/json", StringComparison.OrdinalIgnoreCase)
                || contentType.StartsWith("text/json", StringComparison.OrdinalIgnoreCase)
                || contentType.IndexOf("+json", StringComparison.OrdinalIgnoreCase) >= 0);
    }

    /// <summary>解析并脱敏 JSON，返回单行文本；无效 JSON 不进行字段脱敏，只返回长度受限的原文便于定位格式错误，不能记录含敏感信息的畸形报文。</summary>
    internal static string FormatForLog(string body)
    {
        if (string.IsNullOrEmpty(body)) return "<empty>";
        try
        {
            // 保留 JSON 中的日期字符串、整数精度与字段顺序。
            var token = JsonConvert.DeserializeObject<JToken>(body, new JsonSerializerSettings
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Double
            });
            if (token is null || token.Type == JTokenType.Null) return "null";
            Sanitize(token);
            return token.ToString(Formatting.None);
        }
        catch (JsonException ex)
        {
            const int maxInvalidLength = 4096;
            var preview = body.Length <= maxInvalidLength
                ? body
                : string.Concat(body.Substring(0, maxInvalidLength), "…");
            return $"<invalid JSON: {ex.Message}; totalChars={body.Length}> {preview}";
        }
    }

    private static void Sanitize(JToken token)
    {
        switch (token)
        {
            case JObject obj:
                foreach (var property in obj.Properties().ToList())
                {
                    var value = property.Value;
                    if (ImageKeys.Contains(property.Name))
                    {
                        property.Value = value.Type == JTokenType.Null
                            ? JValue.CreateNull()
                            : new JValue($"<base64 omitted: {ValueLength(value)} chars>");
                        continue;
                    }
                    if (SensitiveKeys.Contains(property.Name))
                    {
                        property.Value = new JValue("***");
                        continue;
                    }
                    Sanitize(value);
                }
                break;
            case JArray array:
                foreach (var item in array) Sanitize(item);
                break;
        }
    }

    private static int ValueLength(JToken value)
    {
        if (value.Type == JTokenType.String) return ((string?)value)?.Length ?? 0;
        return value.ToString(Formatting.None).Length;
    }
}
