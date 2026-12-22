using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using PlateRecognition.Api.Options;

namespace PlateRecognition.Api.Services;

/// <summary>
/// 将设备推送到 /api/push 的 JSON 原文写入应用日志。
/// 保留 JSON 结构与参数名，密码类字段替换为 ***，图片 base64 替换为长度占位符。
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

    private static readonly JsonSerializerOptions LogJsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = false
    };

    private readonly RequestDelegate _next;
    private readonly ProtocolOptions _options;
    private readonly ILogger<RawJsonLoggingMiddleware> _logger;

    public RawJsonLoggingMiddleware(
        RequestDelegate next,
        ProtocolOptions options,
        ILogger<RawJsonLoggingMiddleware> logger)
    {
        _next = next;
        _options = options;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var isPlate = IsPlateRequest(context.Request);
        var logRawBody = isPlate && _options.LogRawRequestBody;
        var logSanitized = ShouldLog(context.Request);
        if (!logRawBody && !logSanitized)
        {
            await _next(context);
            return;
        }

        context.Request.EnableBuffering();
        string body;
        using (var reader = new StreamReader(
                   context.Request.Body,
                   Encoding.UTF8,
                   detectEncodingFromByteOrderMarks: true,
                   bufferSize: 4096,
                   leaveOpen: true))
        {
            body = await reader.ReadToEndAsync(context.RequestAborted);
        }
        context.Request.Body.Position = 0;

        if (logRawBody)
        {
            // 排查设备上报数据：原样输出请求体，不脱敏、不省略 base64、不做长短限制。
            _logger.LogInformation(
                "收到 /api/push/plate 原始请求体 contentType={ContentType} chars={CharCount} remote={RemoteAddress} body={RawBody}",
                context.Request.ContentType ?? string.Empty,
                body.Length,
                context.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
                body);
        }

        if (!logSanitized)
        {
            await _next(context);
            return;
        }

        _logger.LogInformation(
            "设备原始 JSON path={Path} remote={RemoteAddress} body={RawJson}",
            context.Request.Path.Value,
            context.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
            FormatForLog(body));

        await _next(context);
    }

    private static bool IsPlateRequest(HttpRequest request)
        => HttpMethods.IsPost(request.Method)
           && request.Path.Value is { } path
           && string.Equals(path.TrimEnd('/'), "/api/push/plate", StringComparison.OrdinalIgnoreCase);

    private bool ShouldLog(HttpRequest request)
    {
        if (!_options.LogRawJson || !HttpMethods.IsPost(request.Method)) return false;
        if (request.Path.Value is not { } path
            || !path.StartsWith("/api/push", StringComparison.OrdinalIgnoreCase)
            || (path.Length > "/api/push".Length && path["/api/push".Length] != '/'))
            return false;

        var contentType = request.ContentType;
        return contentType is not null
            && (contentType.StartsWith("application/json", StringComparison.OrdinalIgnoreCase)
                || contentType.StartsWith("text/json", StringComparison.OrdinalIgnoreCase)
                || contentType.Contains("+json", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>解析并脱敏 JSON，返回单行文本；无效 JSON 返回长度受限的原文便于定位格式错误。</summary>
    internal static string FormatForLog(string body)
    {
        if (string.IsNullOrEmpty(body)) return "<empty>";
        try
        {
            var node = JsonNode.Parse(body);
            if (node is null) return "null";
            Sanitize(node);
            return node.ToJsonString(LogJsonOptions);
        }
        catch (JsonException ex)
        {
            const int maxInvalidLength = 4096;
            var preview = body.Length <= maxInvalidLength
                ? body
                : string.Concat(body.AsSpan(0, maxInvalidLength), "…");
            return $"<invalid JSON: {ex.Message}; totalChars={body.Length}> {preview}";
        }
    }

    private static void Sanitize(JsonNode node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var key in obj.Select(pair => pair.Key).ToList())
                {
                    var value = obj[key];
                    if (ImageKeys.Contains(key))
                    {
                        obj[key] = value is null
                            ? null
                            : $"<base64 omitted: {ValueLength(value)} chars>";
                        continue;
                    }
                    if (SensitiveKeys.Contains(key))
                    {
                        obj[key] = "***";
                        continue;
                    }
                    if (value is not null) Sanitize(value);
                }
                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    if (item is not null) Sanitize(item);
                }
                break;
        }
    }

    private static int ValueLength(JsonNode value)
    {
        if (value is JsonValue scalar && scalar.TryGetValue<string>(out var text))
            return text.Length;
        return value.ToJsonString(LogJsonOptions).Length;
    }
}
