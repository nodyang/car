using Newtonsoft.Json.Linq;

namespace PlateRecognition.Net481.Models;

/// <summary>从一次请求中解析出的设备身份。</summary>
public sealed class DeviceIdentity
{
    public string DeviceName { get; init; } = string.Empty;
    public string Ipaddr { get; init; } = string.Empty;
    public string SerialNo { get; init; } = string.Empty;
    public string Channel { get; init; } = string.Empty;
    public string Key => !string.IsNullOrWhiteSpace(SerialNo)
        ? SerialNo
        : $"{DeviceName}|{Ipaddr}";

    public bool Matches(string? target)
    {
        if (string.IsNullOrWhiteSpace(target)) return true;
        return string.Equals(target, DeviceName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(target, Ipaddr, StringComparison.OrdinalIgnoreCase)
            || string.Equals(target, SerialNo, StringComparison.OrdinalIgnoreCase)
            || string.Equals(target, Key, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>最近一次心跳或推送后记录下的设备快照。</summary>
public sealed class DeviceRecord
{
    public string Key { get; set; } = string.Empty;
    public string DeviceName { get; set; } = string.Empty;
    public string Ipaddr { get; set; } = string.Empty;
    public string SerialNo { get; set; } = string.Empty;
    public string Port { get; set; } = string.Empty;
    public string ChannelNum { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public bool IsComet { get; set; }
    public string RemoteAddress { get; set; } = string.Empty;
    public DateTimeOffset FirstSeenAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public DateTimeOffset LastHeartbeatAt { get; set; }
    public int HeartbeatCount { get; set; }
    public int PushCount { get; set; }
    public DateTimeOffset? LastPushAt { get; set; }
}

/// <summary>事件环形缓冲中的一条原始事件。</summary>
public sealed class DeviceEvent
{
    public long Id { get; set; }
    public string Type { get; set; } = string.Empty;
    public DateTimeOffset ReceivedAt { get; set; }
    public string DeviceName { get; set; } = string.Empty;
    public string Ipaddr { get; set; } = string.Empty;
    public string SerialNo { get; set; } = string.Empty;
    public string Channel { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string? PlateId { get; set; }
    public bool? IsOffline { get; set; }
    public JToken Payload { get; set; } = JValue.CreateNull();
}

/// <summary>设备回执记录。</summary>
public sealed class CommandCallbackRecord
{
    public long Id { get; set; }
    public string Endpoint { get; set; } = string.Empty;
    public DateTimeOffset ReceivedAt { get; set; }
    public string DeviceName { get; set; } = string.Empty;
    public string Ipaddr { get; set; } = string.Empty;
    public string SerialNo { get; set; } = string.Empty;
    public long? MsgId { get; set; }
    public int? Status { get; set; }
    public int? Code { get; set; }
    public string? Message { get; set; }
    public JToken Payload { get; set; } = JValue.CreateNull();
}

/// <summary>从队列取出的待下发命令。</summary>
public sealed class CommandDelivery
{
    public string Id { get; init; } = string.Empty;
    public CommandPlacement Placement { get; init; }
    public string Description { get; init; } = string.Empty;
    public string? ReplyUrl { get; init; }
    public Dictionary<string, object?> Payload { get; init; } = [];
}

/// <summary>事件查询结果。</summary>
public sealed class EventPage
{
    public int TotalBuffered { get; set; }
    public List<DeviceEvent> Items { get; set; } = [];
}

/// <summary>回执查询结果。</summary>
public sealed class CallbackPage
{
    public int TotalBuffered { get; set; }
    public List<CommandCallbackRecord> Items { get; set; } = [];
}

/// <summary>日志查询结果。</summary>
public sealed class LogSearchResult
{
    public string Directory { get; set; } = string.Empty;
    public int ScannedFiles { get; set; }
    public int MatchedLines { get; set; }
    public List<string> Lines { get; set; } = [];
}
