using System.Text.Json;
using System.Text.Json.Nodes;
using PlateRecognition.Api.Models;
using PlateRecognition.Api.Options;

namespace PlateRecognition.Api.Services;

/// <summary>
/// 线程安全的内存命令队列：按入队顺序保存待下发的 Response_AlarmInfoPlate 字段或顶层消息。
/// 车牌推送只消费 Nested 且目标匹配的命令；comet 心跳可消费全部命令，并优先返回 TopLevel。
/// </summary>
public sealed class DeviceCommandQueue
{
    private sealed class Entry
    {
        public required string Id { get; init; }
        public required CommandPlacement Placement { get; init; }
        public string? TargetDevice { get; init; }
        public string? TargetChannel { get; init; }
        public required JsonObject Payload { get; init; }
        public required string Description { get; init; }
        public string? ReplyUrl { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
    }

    private readonly object _gate = new();
    private readonly LinkedList<Entry> _entries = new();
    private readonly ProtocolOptions _options;
    private long _sequence;

    public DeviceCommandQueue(ProtocolOptions options)
    {
        _options = options;
    }

    public int PendingCount
    {
        get { lock (_gate) return _entries.Count; }
    }

    public CommandEnqueueResponse Enqueue(
        CommandPlacement placement,
        string? targetDevice,
        string? targetChannel,
        JsonObject payload,
        string description,
        string? replyUrl)
    {
        if (payload.Count == 0)
            throw new ApiException("命令 payload 不能为空。");

        lock (_gate)
        {
            if (_entries.Count >= _options.MaxPendingCommands)
                throw new ApiException($"命令队列已满（上限 {_options.MaxPendingCommands} 条），请等待设备取走或调用 DELETE /api/commands 清空。", StatusCodes.Status409Conflict, 409);

            // 命令 ID 使用当前时间 + 递增序号，便于在日志与回执中对应。
            var now = DateTimeOffset.Now;
            var id = $"CMD-{now:yyyyMMddHHmmssfff}-{++_sequence:D4}";
            var entry = new Entry
            {
                Id = id,
                Placement = placement,
                TargetDevice = NullIfWhiteSpace(targetDevice),
                TargetChannel = NullIfWhiteSpace(targetChannel),
                Payload = (JsonObject)payload.DeepClone(),
                Description = description,
                ReplyUrl = replyUrl,
                CreatedAt = now
            };
            _entries.AddLast(entry);

            return new CommandEnqueueResponse
            {
                Id = entry.Id,
                Placement = entry.Placement,
                TargetDevice = entry.TargetDevice,
                TargetChannel = entry.TargetChannel,
                Description = entry.Description,
                ReplyUrl = entry.ReplyUrl,
                CreatedAt = entry.CreatedAt,
                PendingCount = _entries.Count
            };
        }
    }

    public List<QueuedCommandView> Snapshot()
    {
        lock (_gate)
        {
            return _entries.Select(e => new QueuedCommandView
            {
                Id = e.Id,
                Placement = e.Placement,
                RequiresComet = e.Placement == CommandPlacement.TopLevel,
                TargetDevice = e.TargetDevice,
                TargetChannel = e.TargetChannel,
                Description = e.Description,
                CreatedAt = e.CreatedAt,
                Payload = JsonSerializer.Deserialize<Dictionary<string, object?>>(e.Payload.ToJsonString()) ?? []
            }).ToList();
        }
    }

    public bool TryRemove(string id, out QueuedCommandView? removed)
    {
        lock (_gate)
        {
            var node = _entries.First;
            while (node is not null)
            {
                if (string.Equals(node.Value.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    removed = ToView(node.Value);
                    _entries.Remove(node);
                    return true;
                }
                node = node.Next;
            }
        }
        removed = null;
        return false;
    }

    public int Clear()
    {
        lock (_gate)
        {
            var count = _entries.Count;
            _entries.Clear();
            return count;
        }
    }

    /// <summary>comet 轮询取命令：若存在匹配设备的 TopLevel，只返回最早的一条；否则合并所有不冲突的 Nested。</summary>
    public List<CommandDelivery> TakeForCometPolling(DeviceIdentity identity)
    {
        lock (_gate)
        {
            var top = _entries.FirstOrDefault(e =>
                e.Placement == CommandPlacement.TopLevel && MatchesDevice(e, identity));
            if (top is not null)
            {
                _entries.Remove(top);
                return [ToDelivery(top)];
            }

            var selected = new List<CommandDelivery>();
            var usedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var node = _entries.First;
            while (node is not null)
            {
                var next = node.Next;
                var entry = node.Value;
                if (entry.Placement == CommandPlacement.Nested
                    && MatchesDevice(entry, identity)
                    && entry.Payload.All(kv => !usedKeys.Contains(kv.Key)))
                {
                    foreach (var key in entry.Payload.Select(kv => kv.Key)) usedKeys.Add(key);
                    selected.Add(ToDelivery(entry));
                    _entries.Remove(node);
                }
                node = next;
            }
            return selected;
        }
    }

    /// <summary>车牌推送取命令：只消费 Nested、目标设备与通道均匹配且根键不与已有应答冲突的条目。</summary>
    public List<CommandDelivery> TakeForPlatePush(DeviceIdentity identity, string channel, IEnumerable<string> reservedRootKeys)
    {
        lock (_gate)
        {
            var usedKeys = new HashSet<string>(reservedRootKeys, StringComparer.OrdinalIgnoreCase);
            var selected = new List<CommandDelivery>();
            var node = _entries.First;
            while (node is not null)
            {
                var next = node.Next;
                var entry = node.Value;
                if (entry.Placement == CommandPlacement.Nested
                    && MatchesDevice(entry, identity)
                    && MatchesChannel(entry, channel)
                    && entry.Payload.All(kv => !usedKeys.Contains(kv.Key)))
                {
                    foreach (var key in entry.Payload.Select(kv => kv.Key)) usedKeys.Add(key);
                    selected.Add(ToDelivery(entry));
                    _entries.Remove(node);
                }
                node = next;
            }
            return selected;
        }
    }

    private static bool MatchesDevice(Entry entry, DeviceIdentity identity)
        => string.IsNullOrWhiteSpace(entry.TargetDevice) || identity.Matches(entry.TargetDevice);

    private static bool MatchesChannel(Entry entry, string channel)
        => string.IsNullOrWhiteSpace(entry.TargetChannel)
           || string.Equals(entry.TargetChannel, channel, StringComparison.OrdinalIgnoreCase);

    private static CommandDelivery ToDelivery(Entry entry) => new()
    {
        Id = entry.Id,
        Placement = entry.Placement,
        Description = entry.Description,
        ReplyUrl = entry.ReplyUrl,
        Payload = JsonSerializer.Deserialize<Dictionary<string, object?>>(entry.Payload.ToJsonString()) ?? []
    };

    private static QueuedCommandView ToView(Entry entry) => new()
    {
        Id = entry.Id,
        Placement = entry.Placement,
        RequiresComet = entry.Placement == CommandPlacement.TopLevel,
        TargetDevice = entry.TargetDevice,
        TargetChannel = entry.TargetChannel,
        Description = entry.Description,
        CreatedAt = entry.CreatedAt,
        Payload = JsonSerializer.Deserialize<Dictionary<string, object?>>(entry.Payload.ToJsonString()) ?? []
    };

    private static string? NullIfWhiteSpace(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
