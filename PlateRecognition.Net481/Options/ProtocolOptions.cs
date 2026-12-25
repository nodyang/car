namespace PlateRecognition.Net481.Options;

/// <summary>协议与运行时行为配置，对应 appsettings.json 的 Protocol 节。</summary>
public sealed class ProtocolOptions
{
    public const string SectionName = "Protocol";

    /// <summary>
    /// 相机可访问的本服务根地址，如 http://192.168.1.106:5003。
    /// 留空时使用当前设备请求的 Scheme + Host 动态生成回调地址。
    /// </summary>
    public string PublicBaseUrl { get; set; } = string.Empty;

    /// <summary>收到离线补传记录（isoffline=1）时，是否要求相机继续推送下一条，默认 true。</summary>
    public bool ContinueOfflinePush { get; set; } = true;

    /// <summary>内存命令队列容量上限。</summary>
    public int MaxPendingCommands { get; set; } = 5000;

    /// <summary>内存事件环形缓冲区容量。</summary>
    public int MaxStoredEvents { get; set; } = 1000;

    /// <summary>日志目录，相对路径基于程序所在目录。</summary>
    public string LogDirectory { get; set; } = "logs";

    /// <summary>
    /// 收到设备推送到 /api/push 的 JSON 时，是否将脱敏后的完整结构和参数写入日志。
    /// 密码类字段替换为 ***，图片 base64 替换为长度占位符。
    /// </summary>
    public bool LogRawJson { get; set; } = true;

        /// <summary>
        /// 是否在 JSON 模型绑定之前记录 /api/push/plate 的完整请求体（不截断，便于排查设备实际写法）。
        /// 与 LogRawJson 一样，可解析 JSON 中的密码替换为 ***、图片 base64 替换为长度占位符；默认开启。
        /// </summary>
    public bool LogRawRequestBody { get; set; } = true;
}
