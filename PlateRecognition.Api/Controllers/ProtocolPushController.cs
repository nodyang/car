using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc;
using PlateRecognition.Api.Models;
using PlateRecognition.Api.Options;
using PlateRecognition.Api.Services;

namespace PlateRecognition.Api.Controllers;

/// <summary>车牌识别一体机 HTTP 推送协议的设备侧接口（协议第 3 章）。</summary>
[ApiController]
[Route("api/push")]
[Produces("application/json")]
public sealed class ProtocolPushController : ControllerBase
{
    private const string JsonContentType = "application/json; charset=utf-8";
    private static readonly string[] ImageFields = ["imagefile", "imagefragmentfile", "binimagefile"];

    private readonly DeviceCommandQueue _queue;
    private readonly DeviceEventStore _store;
    private readonly ProtocolOptions _options;
    private readonly ILogger<ProtocolPushController> _logger;

    public ProtocolPushController(
        DeviceCommandQueue queue,
        DeviceEventStore store,
        ProtocolOptions options,
        ILogger<ProtocolPushController> logger)
    {
        _queue = queue;
        _store = store;
        _options = options;
        _logger = logger;
    }

    /// <summary>3.1 车牌识别结果推送。应答携带同值 plateid，并可合并下发待发命令。</summary>
    [HttpPost("plate")]
    [Consumes("application/json", "text/json")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(object))]
    public IActionResult ReceivePlate([FromBody] PlatePushRequest request)
    {
        var info = request?.AlarmInfoPlate
            ?? throw new ApiException("AlarmInfoPlate 不能为空。");
        var result = info.Result?.PlateResult;
        var channel = info.Channel ?? string.Empty;
        var identity = new DeviceIdentity
        {
            DeviceName = info.DeviceName ?? string.Empty,
            Ipaddr = info.Ipaddr ?? string.Empty,
            SerialNo = ValueText(info.SerialNo),
            Channel = channel
        };

        var plateNode = ToNode(result?.PlateId);
        var plateIdText = ValueText(result?.PlateId);
        var isOffline = result?.IsOffline == 1;
        var summary = $"车牌识别 license={result?.License ?? string.Empty} type={result?.Type?.ToString(CultureInfo.InvariantCulture) ?? string.Empty} plateid={plateIdText ?? string.Empty} isoffline={result?.IsOffline?.ToString(CultureInfo.InvariantCulture) ?? "未提供"}";
        var raw = RedactImages(ProtocolJson.ToObject(request!));
        _store.RecordPush(identity, "plate", summary, raw, plateIdText, result?.IsOffline.HasValue == true ? isOffline : null);

        _logger.LogInformation(
            "收到车牌识别推送 device={Device} ip={Ip} serialno={SerialNo} channel={Channel} license={License} plateid={PlateId} type={PlateType} isoffline={IsOffline}",
            identity.DeviceName, identity.Ipaddr, identity.SerialNo, channel, result?.License,
            plateIdText, result?.Type, result?.IsOffline);

        var inner = new JsonObject();
        var reserved = new List<string>();
        if (plateNode is not null)
        {
            inner["plateid"] = plateNode;
            reserved.Add("plateid");
        }
        else
        {
            _logger.LogWarning("车牌识别推送缺少 plateid，无法回传重传确认 device={Device} ip={Ip} channel={Channel}", identity.DeviceName, identity.Ipaddr, channel);
        }

        if (isOffline)
        {
            if (plateNode is not null)
            {
                inner["ContinuePushOffline"] = new JsonObject
                {
                    ["plateid"] = plateNode.DeepClone(),
                    ["continue"] = _options.ContinueOfflinePush ? 1 : 0
                };
                reserved.Add("ContinuePushOffline");
            }
            else
            {
                _logger.LogWarning("离线记录缺少 plateid，应答中无法携带 ContinuePushOffline device={Device} channel={Channel}", identity.DeviceName, channel);
            }
        }

        var deliveries = _queue.TakeForPlatePush(identity, channel, reserved);
        foreach (var delivery in deliveries)
        {
            foreach (var pair in delivery.Payload)
                inner[pair.Key] = ToNode(pair.Value);
        }
        if (deliveries.Count > 0)
        {
            _logger.LogInformation("命令随车牌推送下发 device={Device} ip={Ip} channel={Channel} count={Count} commandIds={CommandIds} descriptions={Descriptions}",
                identity.DeviceName, identity.Ipaddr, channel, deliveries.Count,
                string.Join(",", deliveries.Select(d => d.Id)), string.Join(" | ", deliveries.Select(d => d.Description)));
        }

        var response = new JsonObject { ["Response_AlarmInfoPlate"] = inner };
        return Content(ProtocolJson.Serialize(response), JsonContentType);
    }

    /// <summary>3.2 IO 输入触发推送。</summary>
    [HttpPost("gio-in")]
    [Consumes("application/json", "text/json")]
    [ProducesResponseType(typeof(ProtocolAck), StatusCodes.Status200OK)]
    public IActionResult ReceiveGioIn([FromBody] GioInPushRequest request)
    {
        var info = request?.AlarmGioIn ?? throw new ApiException("AlarmGioIn 不能为空。");
        var trigger = info.Result?.TriggerResult;
        var identity = new DeviceIdentity
        {
            DeviceName = info.DeviceName ?? string.Empty,
            Ipaddr = info.Ipaddr ?? string.Empty,
            SerialNo = ValueText(info.SerialNo)
        };
        var summary = $"IO 输入触发 source={trigger?.Source?.ToString(CultureInfo.InvariantCulture) ?? string.Empty} value={trigger?.Value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty}";
        _store.RecordPush(identity, "gio_in", summary, ProtocolJson.ToElement(request!));
        _logger.LogInformation("收到 IO 输入触发 device={Device} ip={Ip} serialno={SerialNo} source={Source} value={Value}",
            identity.DeviceName, identity.Ipaddr, identity.SerialNo, trigger?.Source, trigger?.Value);
        return Ok(new ProtocolAck());
    }

    /// <summary>3.3 串口数据推送。</summary>
    [HttpPost("serial-data")]
    [Consumes("application/json", "text/json")]
    [ProducesResponseType(typeof(ProtocolAck), StatusCodes.Status200OK)]
    public IActionResult ReceiveSerialData([FromBody] SerialDataPushRequest request)
    {
        var data = request?.SerialData ?? throw new ApiException("SerialData 不能为空。");
        var identity = new DeviceIdentity
        {
            DeviceName = data.DeviceName ?? string.Empty,
            Ipaddr = data.Ipaddr ?? string.Empty,
            SerialNo = ValueText(data.SerialNo),
            Channel = data.Channel ?? string.Empty
        };
        var summary = $"串口数据 channel={data.SerialChannel?.ToString(CultureInfo.InvariantCulture) ?? string.Empty} dataLen={data.DataLen?.ToString(CultureInfo.InvariantCulture) ?? string.Empty}";
        _store.RecordPush(identity, "serial_data", summary, ProtocolJson.ToElement(request!));
        _logger.LogInformation("收到串口数据推送 device={Device} ip={Ip} serialno={SerialNo} channel={Channel} serialChannel={SerialChannel} dataLen={DataLen}",
            identity.DeviceName, identity.Ipaddr, identity.SerialNo, identity.Channel, data.SerialChannel, data.DataLen);
        return Ok(new ProtocolAck());
    }

    /// <summary>3.4 设备主动上传识别图片或视频帧（base64 不写日志）。</summary>
    [HttpPost("trigger-image")]
    [Consumes("application/json", "text/json")]
    [ProducesResponseType(typeof(ProtocolAck), StatusCodes.Status200OK)]
    public IActionResult ReceiveTriggerImage([FromBody] TriggerImagePushRequest request)
    {
        var image = request?.TriggerImage ?? throw new ApiException("TriggerImage 不能为空。");
        var identity = new DeviceIdentity { Ipaddr = request!.Ipaddr ?? string.Empty };
        var summary = $"截图上传 imageLen={image.ImageFileLen?.ToString(CultureInfo.InvariantCulture) ?? image.ImageFile?.Length.ToString(CultureInfo.InvariantCulture) ?? string.Empty}";
        _store.RecordPush(identity, "trigger_image", summary, RedactImages(ProtocolJson.ToObject(request)));
        _logger.LogInformation("收到截图上传 ip={Ip} declaredLen={DeclaredLen} base64Chars={Base64Chars}", identity.Ipaddr, image.ImageFileLen, image.ImageFile?.Length ?? 0);
        return Ok(new ProtocolAck());
    }

    /// <summary>3.5 道闸控制状态通知。</summary>
    [HttpPost("barrier-gate")]
    [Consumes("application/json", "text/json")]
    [ProducesResponseType(typeof(ProtocolAck), StatusCodes.Status200OK)]
    public IActionResult ReceiveBarrierGate([FromBody] BarrierGateStatusPushRequest request)
    {
        if (request is null) throw new ApiException("请求体不能为空。");
        var identity = new DeviceIdentity
        {
            DeviceName = request.DeviceName ?? string.Empty,
            Ipaddr = request.Ipaddr ?? string.Empty,
            SerialNo = ValueText(request.SerialNo),
            Channel = request.Channel ?? string.Empty
        };
        var status = request.Result;
        var summary = $"道闸状态 cmd={request.Cmd ?? string.Empty} gate_status={status?.GateStatus?.ToString(CultureInfo.InvariantCulture) ?? string.Empty} gate_ctrl_id={status?.GateCtrlId?.ToString(CultureInfo.InvariantCulture) ?? string.Empty} connect_status={status?.ConnectStatus?.ToString(CultureInfo.InvariantCulture) ?? string.Empty}";
        _store.RecordPush(identity, "barrier_gate", summary, ProtocolJson.ToElement(request));
        _logger.LogInformation("收到道闸状态推送 device={Device} ip={Ip} channel={Channel} cmd={Cmd} gateStatus={GateStatus} gateCtrlId={GateCtrlId} connectStatus={ConnectStatus} enable={Enable}",
            identity.DeviceName, identity.Ipaddr, identity.Channel, request.Cmd, status?.GateStatus, status?.GateCtrlId, status?.ConnectStatus, status?.Enable);
        return Ok(new ProtocolAck());
    }

    /// <summary>3.6 设备注册 / 普通心跳（multipart/form-data 或 x-www-form-urlencoded）。</summary>
    [HttpPost("heartbeat")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(object))]
    public IActionResult Heartbeat([FromForm] HeartbeatRequest request, [FromQuery] string? mode = null, [FromQuery] string? comet = null)
    {
        var wantsComet = IsCometFlag(mode) || IsCometFlag(comet)
            || IsCometFlag(Request.Headers["X-Device-Mode"].FirstOrDefault())
            || IsCometFlag(Request.Headers["X-Comet"].FirstOrDefault());
        return HandleHeartbeat(request, wantsComet);
    }

    /// <summary>3.6.1 comet 轮询：表单字段与普通心跳相同，但应答立即携带队列中的命令。</summary>
    [HttpPost("comet")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(object))]
    public IActionResult Comet([FromForm] HeartbeatRequest request) => HandleHeartbeat(request, true);

    /// <summary>3.7.5.2 设备对白名单增删命令的异步回执。</summary>
    [HttpPost("whitelist-reply")]
    [Consumes("application/json", "text/json")]
    [ProducesResponseType(typeof(ProtocolAck), StatusCodes.Status200OK)]
    public IActionResult ReceiveWhiteListReply([FromBody] WhiteListReplyRequest request)
    {
        var reply = request?.WhiteListReplayOperate ?? throw new ApiException("white_list_replay_operate 不能为空。");
        var record = _store.RecordCallback("whitelist-reply", new DeviceIdentity(), ProtocolJson.ToElement(request!), reply.MsgId, reply.Status);
        _logger.LogInformation("收到白名单操作回执 id={CallbackId} msgId={MsgId} status={Status}", record.Id, reply.MsgId, reply.Status);
        return Ok(new ProtocolAck());
    }

    /// <summary>LCD 屏显 / 广告配置与场景控制的异步执行结果回执。</summary>
    [HttpPost("ad-reply")]
    [Consumes("application/json", "text/json")]
    [ProducesResponseType(typeof(ProtocolAck), StatusCodes.Status200OK)]
    public IActionResult ReceiveAdReply([FromBody] DeviceAdReplyRequest request)
    {
        if (request is null) throw new ApiException("请求体不能为空。");
        var record = _store.RecordCallback("ad-reply", new DeviceIdentity(), ProtocolJson.ToElement(request), code: request.Code, message: request.Msg);
        _logger.LogInformation("收到 LCD 命令回执 id={CallbackId} code={Code} msg={Msg} resultKeys={ResultKeys}",
            record.Id, request.Code, request.Msg, request.Result is null ? string.Empty : string.Join(",", request.Result.Keys));
        return Ok(new ProtocolAck());
    }

    private IActionResult HandleHeartbeat(HeartbeatRequest request, bool isComet)
    {
        if (request is null) throw new ApiException("心跳表单不能为空。");
        var identity = new DeviceIdentity
        {
            DeviceName = request.DeviceName ?? string.Empty,
            Ipaddr = request.Ipaddr ?? string.Empty,
            SerialNo = request.SerialNo ?? string.Empty,
            Channel = request.ChannelNum ?? string.Empty
        };
        var remote = HttpContext.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
        var raw = JsonSerializer.SerializeToElement(new
        {
            device_name = identity.DeviceName,
            ipaddr = identity.Ipaddr,
            port = request.Port ?? string.Empty,
            user_name = request.UserName ?? string.Empty,
            serialno = identity.SerialNo,
            channel_num = identity.Channel
        });
        _store.RecordHeartbeat(identity, request.Port ?? string.Empty, request.ChannelNum ?? string.Empty,
            request.UserName ?? string.Empty, request.PassWd ?? string.Empty, isComet, remote, raw);

        _logger.LogInformation("{Mode} device={Device} ip={Ip} serialno={SerialNo} port={Port} user={User} channelNum={ChannelNum} remote={Remote}",
            isComet ? "收到 comet 轮询" : "收到设备心跳", identity.DeviceName, identity.Ipaddr, identity.SerialNo, request.Port, request.UserName, identity.Channel, remote);

        if (!isComet)
            return Ok(new ProtocolAck());

        var deliveries = _queue.TakeForCometPolling(identity);
        if (deliveries.Count == 0)
            return Content("{}", JsonContentType);

        _logger.LogInformation("命令经 comet 下发 device={Device} ip={Ip} serialno={SerialNo} count={Count} commandIds={CommandIds} descriptions={Descriptions}",
            identity.DeviceName, identity.Ipaddr, identity.SerialNo, deliveries.Count,
            string.Join(",", deliveries.Select(d => d.Id)), string.Join(" | ", deliveries.Select(d => d.Description)));

        var topLevel = deliveries.FirstOrDefault(d => d.Placement == CommandPlacement.TopLevel);
        if (topLevel is not null)
            return Content(ProtocolJson.Serialize(ProtocolJson.FromDictionary(topLevel.Payload)), JsonContentType);

        var inner = new JsonObject();
        foreach (var delivery in deliveries)
        {
            foreach (var pair in delivery.Payload)
                inner[pair.Key] = ToNode(pair.Value);
        }
        return Content(ProtocolJson.Serialize(new JsonObject { ["Response_AlarmInfoPlate"] = inner }), JsonContentType);
    }

    private static bool IsCometFlag(string? value)
        => string.Equals(value, "comet", StringComparison.OrdinalIgnoreCase)
           || string.Equals(value, "1", StringComparison.Ordinal)
           || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);

    private static string ValueText(object? value)
    {
        if (value is null) return string.Empty;
        if (value is JsonElement element)
        {
            return element.ValueKind switch
            {
                JsonValueKind.String => element.GetString() ?? string.Empty,
                JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
                _ => element.GetRawText()
            };
        }
        if (value is JsonNode node) return node.ToJsonString().Trim('"');
        return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
    }

    private static JsonNode? ToNode(object? value)
    {
        if (value is null) return null;
        if (value is JsonElement element) return JsonNode.Parse(element.GetRawText());
        if (value is JsonNode node) return node.DeepClone();
        return JsonSerializer.SerializeToNode(value, ProtocolJson.Options);
    }

    /// <summary>去掉事件副本中的 base64 图像内容，保留 *_Len 与其余全部字段。</summary>
    private static JsonElement RedactImages(JsonObject root)
    {
        Walk(root);
        return JsonSerializer.SerializeToElement(root, ProtocolJson.Options);

        static void Walk(JsonNode? node)
        {
            if (node is JsonObject obj)
            {
                foreach (var key in obj.Select(kv => kv.Key).ToList())
                {
                    if (ImageFields.Contains(key, StringComparer.OrdinalIgnoreCase))
                    {
                        obj.Remove(key);
                        continue;
                    }
                    Walk(obj[key]);
                }
            }
            else if (node is JsonArray array)
            {
                foreach (var item in array) Walk(item);
            }
        }
    }
}
