using System.Text.Json;
using PlateRecognition.Api.Models;
using PlateRecognition.Api.Options;

namespace PlateRecognition.Api.Services;

/// <summary>线程安全的设备、事件与回执内存存储。所有快照均为副本，可安全序列化。</summary>
public sealed class DeviceEventStore
{
    private readonly object _gate = new();
    private readonly Dictionary<string, DeviceRecord> _devices = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<DeviceEvent> _events = [];
    private readonly List<CommandCallbackRecord> _callbacks = [];
    private readonly ProtocolOptions _options;
    private long _eventSequence;
    private long _callbackSequence;

    public DeviceEventStore(ProtocolOptions options)
    {
        _options = options;
    }

    public DeviceRecord RecordHeartbeat(
        DeviceIdentity identity,
        string port,
        string channelNum,
        string userName,
        string passWd,
        bool isComet,
        string remoteAddress,
        JsonElement raw)
    {
        lock (_gate)
        {
            var now = DateTimeOffset.Now;
            var device = GetOrCreateDevice(identity, now);
            if (!string.IsNullOrEmpty(port)) device.Port = port;
            if (!string.IsNullOrEmpty(channelNum)) device.ChannelNum = channelNum;
            if (!string.IsNullOrEmpty(userName)) device.UserName = userName;
            device.IsComet = isComet;
            device.RemoteAddress = remoteAddress;
            device.LastSeenAt = now;
            device.LastHeartbeatAt = now;
            device.HeartbeatCount++;

            var summary = isComet
                ? $"comet 轮询 device={identity.DeviceName} ip={identity.Ipaddr} serialno={identity.SerialNo}"
                : $"心跳 device={identity.DeviceName} ip={identity.Ipaddr} serialno={identity.SerialNo} user={userName}";
            AddEventCore(new DeviceEvent
            {
                Type = "heartbeat",
                ReceivedAt = now,
                DeviceName = identity.DeviceName,
                Ipaddr = identity.Ipaddr,
                SerialNo = identity.SerialNo,
                Channel = channelNum,
                Summary = summary,
                Payload = RedactHeartbeat(raw)
            });
            return CloneDevice(device);
        }
    }

    public DeviceEvent RecordPush(
        DeviceIdentity identity,
        string type,
        string summary,
        JsonElement raw,
        string? plateId = null,
        bool? isOffline = null)
    {
        lock (_gate)
        {
            var now = DateTimeOffset.Now;
            var device = GetOrCreateDevice(identity, now);
            if (!string.IsNullOrEmpty(identity.Channel)) device.ChannelNum = identity.Channel;
            device.LastSeenAt = now;
            device.LastPushAt = now;
            device.PushCount++;

            var item = new DeviceEvent
            {
                Type = type,
                ReceivedAt = now,
                DeviceName = identity.DeviceName,
                Ipaddr = identity.Ipaddr,
                SerialNo = identity.SerialNo,
                Channel = identity.Channel,
                Summary = summary,
                PlateId = plateId,
                IsOffline = isOffline,
                Payload = raw.Clone()
            };
            AddEventCore(item);
            return CloneEvent(item);
        }
    }

    public CommandCallbackRecord RecordCallback(
        string endpoint,
        DeviceIdentity identity,
        JsonElement raw,
        long? msgId = null,
        int? status = null,
        int? code = null,
        string? message = null)
    {
        lock (_gate)
        {
            var now = DateTimeOffset.Now;
            var device = GetOrCreateDevice(identity, now);
            device.LastSeenAt = now;
            var record = new CommandCallbackRecord
            {
                Id = ++_callbackSequence,
                Endpoint = endpoint,
                ReceivedAt = now,
                DeviceName = identity.DeviceName,
                Ipaddr = identity.Ipaddr,
                SerialNo = identity.SerialNo,
                MsgId = msgId,
                Status = status,
                Code = code,
                Message = message,
                Payload = raw.Clone()
            };
            _callbacks.Add(record);
            if (_callbacks.Count > _options.MaxStoredEvents)
                _callbacks.RemoveRange(0, _callbacks.Count - _options.MaxStoredEvents);
            return CloneCallback(record);
        }
    }

    public EventPage GetEvents(string? type, string? device, int limit)
    {
        lock (_gate)
        {
            IEnumerable<DeviceEvent> query = _events;
            if (!string.IsNullOrWhiteSpace(type))
                query = query.Where(e => string.Equals(e.Type, type.Trim(), StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(device))
            {
                var needle = device.Trim();
                query = query.Where(e =>
                    e.DeviceName.Contains(needle, StringComparison.OrdinalIgnoreCase)
                    || e.Ipaddr.Contains(needle, StringComparison.OrdinalIgnoreCase)
                    || e.SerialNo.Contains(needle, StringComparison.OrdinalIgnoreCase));
            }
            return new EventPage
            {
                TotalBuffered = _events.Count,
                Items = query.Reverse().Take(limit).Select(CloneEvent).ToList()
            };
        }
    }

    public CallbackPage GetCallbacks(int limit)
    {
        lock (_gate)
        {
            return new CallbackPage
            {
                TotalBuffered = _callbacks.Count,
                Items = _callbacks.AsEnumerable().Reverse().Take(limit).Select(CloneCallback).ToList()
            };
        }
    }

    public bool TryGetEvent(long id, out DeviceEvent? item)
    {
        lock (_gate)
        {
            var found = _events.FirstOrDefault(e => e.Id == id);
            if (found is not null)
            {
                item = CloneEvent(found);
                return true;
            }
        }
        item = null;
        return false;
    }

    public List<DeviceRecord> GetDevices()
    {
        lock (_gate)
            return _devices.Values.OrderByDescending(d => d.LastSeenAt).Select(CloneDevice).ToList();
    }

    public bool TryGetDevice(string key, out DeviceRecord? device)
    {
        lock (_gate)
        {
            if (_devices.TryGetValue(key, out var found))
            {
                device = CloneDevice(found);
                return true;
            }
        }
        device = null;
        return false;
    }

    public int ClearEvents()
    {
        lock (_gate)
        {
            var count = _events.Count;
            _events.Clear();
            return count;
        }
    }

    public int ClearCallbacks()
    {
        lock (_gate)
        {
            var count = _callbacks.Count;
            _callbacks.Clear();
            return count;
        }
    }

    private DeviceRecord GetOrCreateDevice(DeviceIdentity identity, DateTimeOffset now)
    {
        if (!_devices.TryGetValue(identity.Key, out var device))
        {
            device = new DeviceRecord
            {
                Key = identity.Key,
                FirstSeenAt = now
            };
            _devices[identity.Key] = device;
        }
        if (!string.IsNullOrEmpty(identity.DeviceName)) device.DeviceName = identity.DeviceName;
        if (!string.IsNullOrEmpty(identity.Ipaddr)) device.Ipaddr = identity.Ipaddr;
        if (!string.IsNullOrEmpty(identity.SerialNo)) device.SerialNo = identity.SerialNo;
        return device;
    }

    private void AddEventCore(DeviceEvent item)
    {
        item.Id = ++_eventSequence;
        _events.Add(item);
        if (_events.Count > _options.MaxStoredEvents)
            _events.RemoveRange(0, _events.Count - _options.MaxStoredEvents);
    }

    private static DeviceRecord CloneDevice(DeviceRecord d) => new()
    {
        Key = d.Key,
        DeviceName = d.DeviceName,
        Ipaddr = d.Ipaddr,
        SerialNo = d.SerialNo,
        Port = d.Port,
        ChannelNum = d.ChannelNum,
        UserName = d.UserName,
        IsComet = d.IsComet,
        RemoteAddress = d.RemoteAddress,
        FirstSeenAt = d.FirstSeenAt,
        LastSeenAt = d.LastSeenAt,
        LastHeartbeatAt = d.LastHeartbeatAt,
        HeartbeatCount = d.HeartbeatCount,
        PushCount = d.PushCount,
        LastPushAt = d.LastPushAt
    };

    private static DeviceEvent CloneEvent(DeviceEvent e) => new()
    {
        Id = e.Id,
        Type = e.Type,
        ReceivedAt = e.ReceivedAt,
        DeviceName = e.DeviceName,
        Ipaddr = e.Ipaddr,
        SerialNo = e.SerialNo,
        Channel = e.Channel,
        Summary = e.Summary,
        PlateId = e.PlateId,
        IsOffline = e.IsOffline,
        Payload = e.Payload.Clone()
    };

    private static CommandCallbackRecord CloneCallback(CommandCallbackRecord c) => new()
    {
        Id = c.Id,
        Endpoint = c.Endpoint,
        ReceivedAt = c.ReceivedAt,
        DeviceName = c.DeviceName,
        Ipaddr = c.Ipaddr,
        SerialNo = c.SerialNo,
        MsgId = c.MsgId,
        Status = c.Status,
        Code = c.Code,
        Message = c.Message,
        Payload = c.Payload.Clone()
    };

    private static JsonElement RedactHeartbeat(JsonElement raw)
    {
        if (raw.ValueKind != JsonValueKind.Object) return raw.Clone();
        var node = System.Text.Json.Nodes.JsonNode.Parse(raw.GetRawText()) as System.Text.Json.Nodes.JsonObject;
        if (node is null) return raw.Clone();
        node.Remove("pass_wd");
        node.Remove("passwd");
        node.Remove("password");
        return JsonSerializer.SerializeToElement(node);
    }
}
