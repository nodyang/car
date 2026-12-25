using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Web.Http;
using Microsoft.Owin;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PlateRecognition.Net481.Models;
using PlateRecognition.Net481.Options;
using PlateRecognition.Net481.Services;
using Serilog;

namespace PlateRecognition.Net481.Controllers;

/// <summary>车牌识别一体机 HTTP 推送协议的设备侧接口（协议第 3 章）。</summary>
[RoutePrefix("api/push")]
public sealed class ProtocolPushController : ApiController
{
    private const string JsonContentType = "application/json; charset=utf-8";
    private static readonly string[] ImageFields = { "imagefile", "imagefragmentfile", "binimagefile" };
    private static readonly Serilog.ILogger Logger = Log.ForContext<ProtocolPushController>();

    private readonly DeviceCommandQueue _queue;
    private readonly DeviceEventStore _store;
    private readonly ProtocolOptions _options;

    public ProtocolPushController(DeviceCommandQueue queue, DeviceEventStore store, ProtocolOptions options)
    {
        _queue = queue;
        _store = store;
        _options = options;
    }

    /// <summary>3.1 车牌识别结果推送。应答携带同值 plateid，并可合并下发待发命令。</summary>
    [HttpPost]
    [Route("plate")]
    public HttpResponseMessage ReceivePlate([FromBody] PlatePushRequest request)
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

        var plateNode = result?.PlateId is null ? null : ProtocolJson.ToToken(result.PlateId);
        var plateIdText = ValueText(result?.PlateId);
        var isOffline = result?.IsOffline == 1;
        var summary = $"车牌识别 license={result?.License ?? string.Empty} type={result?.Type?.ToString(CultureInfo.InvariantCulture) ?? string.Empty} plateid={plateIdText} isoffline={result?.IsOffline?.ToString(CultureInfo.InvariantCulture) ?? "未提供"}";
        var raw = RedactImages(ProtocolJson.ToObject(request));
        _store.RecordPush(identity, "plate", summary, raw, plateIdText, result?.IsOffline.HasValue == true ? isOffline : null);

        Logger.Information(
            "收到车牌识别推送 device={Device} ip={Ip} serialno={SerialNo} channel={Channel} license={License} plateid={PlateId} type={PlateType} isoffline={IsOffline}",
            identity.DeviceName, identity.Ipaddr, identity.SerialNo, channel, result?.License,
            plateIdText, result?.Type, result?.IsOffline);

        var inner = new JObject();
        var reserved = new List<string>();
        if (plateNode is not null)
        {
            inner["plateid"] = plateNode;
            reserved.Add("plateid");
        }
        else
        {
            Logger.Warning("车牌识别推送缺少 plateid，无法回传重传确认 device={Device} ip={Ip} channel={Channel}", identity.DeviceName, identity.Ipaddr, channel);
        }

        if (isOffline)
        {
            if (plateNode is not null)
            {
                inner["ContinuePushOffline"] = new JObject
                {
                    ["plateid"] = plateNode.DeepClone(),
                    ["continue"] = _options.ContinueOfflinePush ? 1 : 0
                };
                reserved.Add("ContinuePushOffline");
            }
            else
            {
                Logger.Warning("离线记录缺少 plateid，应答中无法携带 ContinuePushOffline device={Device} channel={Channel}", identity.DeviceName, channel);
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
            Logger.Information("命令随车牌推送下发 device={Device} ip={Ip} channel={Channel} count={Count} commandIds={CommandIds} descriptions={Descriptions}",
                identity.DeviceName, identity.Ipaddr, channel, deliveries.Count,
                string.Join(",", deliveries.Select(d => d.Id)), string.Join(" | ", deliveries.Select(d => d.Description)));
        }

        var response = new JObject { ["Response_AlarmInfoPlate"] = inner };
        return JsonResponse(ProtocolJson.Serialize(response));
    }

    /// <summary>3.2 IO 输入触发推送。</summary>
    [HttpPost]
    [Route("gio-in")]
    public ProtocolAck ReceiveGioIn([FromBody] GioInPushRequest request)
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
        _store.RecordPush(identity, "gio_in", summary, ProtocolJson.ToObject(request));
        Logger.Information("收到 IO 输入触发 device={Device} ip={Ip} serialno={SerialNo} source={Source} value={Value}",
            identity.DeviceName, identity.Ipaddr, identity.SerialNo, trigger?.Source, trigger?.Value);
        return new ProtocolAck();
    }

    /// <summary>3.3 串口数据推送。</summary>
    [HttpPost]
    [Route("serial-data")]
    public ProtocolAck ReceiveSerialData([FromBody] SerialDataPushRequest request)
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
        _store.RecordPush(identity, "serial_data", summary, ProtocolJson.ToObject(request));
        Logger.Information("收到串口数据推送 device={Device} ip={Ip} serialno={SerialNo} channel={Channel} serialChannel={SerialChannel} dataLen={DataLen}",
            identity.DeviceName, identity.Ipaddr, identity.SerialNo, identity.Channel, data.SerialChannel, data.DataLen);
        return new ProtocolAck();
    }

    /// <summary>3.4 设备主动上传识别图片或视频帧（base64 不写日志）。</summary>
    [HttpPost]
    [Route("trigger-image")]
    public ProtocolAck ReceiveTriggerImage([FromBody] TriggerImagePushRequest request)
    {
        var image = request?.TriggerImage ?? throw new ApiException("TriggerImage 不能为空。");
        var identity = new DeviceIdentity { Ipaddr = request.Ipaddr ?? string.Empty };
        var summary = $"截图上传 imageLen={image.ImageFileLen?.ToString(CultureInfo.InvariantCulture) ?? image.ImageFile?.Length.ToString(CultureInfo.InvariantCulture) ?? string.Empty}";
        _store.RecordPush(identity, "trigger_image", summary, RedactImages(ProtocolJson.ToObject(request)));
        Logger.Information("收到截图上传 ip={Ip} declaredLen={DeclaredLen} base64Chars={Base64Chars}", identity.Ipaddr, image.ImageFileLen, image.ImageFile?.Length ?? 0);
        return new ProtocolAck();
    }

    /// <summary>3.5 道闸控制状态通知。</summary>
    [HttpPost]
    [Route("barrier-gate")]
    public ProtocolAck ReceiveBarrierGate([FromBody] BarrierGateStatusPushRequest request)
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
        _store.RecordPush(identity, "barrier_gate", summary, ProtocolJson.ToObject(request));
        Logger.Information("收到道闸状态推送 device={Device} ip={Ip} channel={Channel} cmd={Cmd} gateStatus={GateStatus} gateCtrlId={GateCtrlId} connectStatus={ConnectStatus} enable={Enable}",
            identity.DeviceName, identity.Ipaddr, identity.Channel, request.Cmd, status?.GateStatus, status?.GateCtrlId, status?.ConnectStatus, status?.Enable);
        return new ProtocolAck();
    }

    /// <summary>3.6 设备注册 / 普通心跳（multipart/form-data 或 x-www-form-urlencoded）。</summary>
    [HttpPost]
    [Route("heartbeat")]
    public async Task<HttpResponseMessage> Heartbeat(
        [FromUri] string mode = null,
        [FromUri] string comet = null)
    {
        var wantsComet = IsCometFlag(mode) || IsCometFlag(comet)
            || IsCometFlag(Header("X-Device-Mode"))
            || IsCometFlag(Header("X-Comet"));
        var request = await ReadHeartbeatAsync();
        return HandleHeartbeat(request, wantsComet);
    }

    /// <summary>3.6.1 comet 轮询：表单字段与普通心跳相同，但应答立即携带队列中的命令。</summary>
    [HttpPost]
    [Route("comet")]
    public async Task<HttpResponseMessage> Comet()
    {
        var request = await ReadHeartbeatAsync();
        return HandleHeartbeat(request, true);
    }

    /// <summary>3.7.5.2 设备对白名单增删命令的异步回执。</summary>
    [HttpPost]
    [Route("whitelist-reply")]
    public ProtocolAck ReceiveWhiteListReply([FromBody] WhiteListReplyRequest request)
    {
        var reply = request?.WhiteListReplayOperate ?? throw new ApiException("white_list_replay_operate 不能为空。");
        var record = _store.RecordCallback("whitelist-reply", new DeviceIdentity(), ProtocolJson.ToObject(request), reply.MsgId, reply.Status);
        Logger.Information("收到白名单操作回执 id={CallbackId} msgId={MsgId} status={Status}", record.Id, reply.MsgId, reply.Status);
        return new ProtocolAck();
    }

    /// <summary>LCD 屏显 / 广告配置与场景控制的异步执行结果回执。</summary>
    [HttpPost]
    [Route("ad-reply")]
    public ProtocolAck ReceiveAdReply([FromBody] DeviceAdReplyRequest request)
    {
        if (request is null) throw new ApiException("请求体不能为空。");
        var record = _store.RecordCallback("ad-reply", new DeviceIdentity(), ProtocolJson.ToObject(request), code: request.Code, message: request.Msg);
        Logger.Information("收到 LCD 命令回执 id={CallbackId} code={Code} msg={Msg} resultKeys={ResultKeys}",
            record.Id, request.Code, request.Msg, request.Result is null ? string.Empty : string.Join(",", request.Result.Keys));
        return new ProtocolAck();
    }

    private HttpResponseMessage HandleHeartbeat(HeartbeatRequest request, bool isComet)
    {
        var identity = new DeviceIdentity
        {
            DeviceName = request.DeviceName ?? string.Empty,
            Ipaddr = request.Ipaddr ?? string.Empty,
            SerialNo = request.SerialNo ?? string.Empty,
            Channel = request.ChannelNum ?? string.Empty
        };
        var remote = Request.GetOwinContext().Request.RemoteIpAddress ?? string.Empty;
        var raw = new JObject
        {
            ["device_name"] = identity.DeviceName,
            ["ipaddr"] = identity.Ipaddr,
            ["port"] = request.Port ?? string.Empty,
            ["user_name"] = request.UserName ?? string.Empty,
            ["serialno"] = identity.SerialNo,
            ["channel_num"] = identity.Channel
        };
        _store.RecordHeartbeat(identity, request.Port ?? string.Empty, request.ChannelNum ?? string.Empty,
            request.UserName ?? string.Empty, request.PassWd ?? string.Empty, isComet, remote, raw);

        Logger.Information("{Mode} device={Device} ip={Ip} serialno={SerialNo} port={Port} user={User} channelNum={ChannelNum} remote={Remote}",
            isComet ? "收到 comet 轮询" : "收到设备心跳", identity.DeviceName, identity.Ipaddr, identity.SerialNo, request.Port, request.UserName, identity.Channel, remote);

        if (!isComet)
            return JsonResponse(ProtocolJson.Serialize(ProtocolJson.ToObject(new ProtocolAck())));

        var deliveries = _queue.TakeForCometPolling(identity);
        if (deliveries.Count == 0)
            return JsonResponse("{}");

        Logger.Information("命令经 comet 下发 device={Device} ip={Ip} serialno={SerialNo} count={Count} commandIds={CommandIds} descriptions={Descriptions}",
            identity.DeviceName, identity.Ipaddr, identity.SerialNo, deliveries.Count,
            string.Join(",", deliveries.Select(d => d.Id)), string.Join(" | ", deliveries.Select(d => d.Description)));

        var topLevel = deliveries.FirstOrDefault(d => d.Placement == CommandPlacement.TopLevel);
        if (topLevel is not null)
            return JsonResponse(ProtocolJson.Serialize(ProtocolJson.FromDictionary(topLevel.Payload)));

        var inner = new JObject();
        foreach (var delivery in deliveries)
        {
            foreach (var pair in delivery.Payload)
                inner[pair.Key] = ToNode(pair.Value);
        }
        return JsonResponse(ProtocolJson.Serialize(new JObject { ["Response_AlarmInfoPlate"] = inner }));
    }

    private async Task<HeartbeatRequest> ReadHeartbeatAsync()
    {
        var content = Request.Content;
        if (content is null) throw new ApiException("心跳表单不能为空。");
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (content.IsFormData())
        {
            var form = await content.ReadAsFormDataAsync();
            foreach (var key in form.AllKeys)
            {
                if (key is not null) fields[key] = form[key] ?? string.Empty;
            }
        }
        else if (content.IsMimeMultipartContent())
        {
            var provider = await content.ReadAsMultipartAsync();
            foreach (var part in provider.Contents)
            {
                var name = part.Headers.ContentDisposition?.Name?.Trim('"');
                if (string.IsNullOrEmpty(name)) continue;
                fields[name] = await part.ReadAsStringAsync();
            }
        }
        else
        {
            throw new ApiException("心跳须使用 multipart/form-data 或 application/x-www-form-urlencoded 表单。");
        }

        if (fields.Count == 0) throw new ApiException("心跳表单不能为空。");
        return new HeartbeatRequest
        {
            DeviceName = Field(fields, "device_name"),
            Ipaddr = Field(fields, "ipaddr"),
            Port = Field(fields, "port"),
            UserName = Field(fields, "user_name"),
            PassWd = Field(fields, "pass_wd"),
            SerialNo = Field(fields, "serialno"),
            ChannelNum = Field(fields, "channel_num")
        };
    }

    private static string Field(Dictionary<string, string> fields, string name)
        => fields.TryGetValue(name, out var value) ? value : string.Empty;

    private string Header(string name)
    {
        return Request.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;
    }

    private static bool IsCometFlag(string value)
        => string.Equals(value, "comet", StringComparison.OrdinalIgnoreCase)
           || string.Equals(value, "1", StringComparison.Ordinal)
           || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);

    private static string ValueText(object value)
    {
        if (value is null) return string.Empty;
        if (value is JValue jValue)
        {
            if (jValue.Type is JTokenType.Null or JTokenType.Undefined) return string.Empty;
            if (jValue.Type == JTokenType.String) return (string)jValue.Value<string>() ?? string.Empty;
            return Convert.ToString(jValue.Value, CultureInfo.InvariantCulture) ?? string.Empty;
        }
        if (value is JToken token)
        {
            if (token.Type is JTokenType.Null or JTokenType.Undefined) return string.Empty;
            return token.Type == JTokenType.String ? (string)token.Value<string>() : token.ToString(Formatting.None);
        }
        return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
    }

    private static JToken ToNode(object value)
        => value is null ? JValue.CreateNull() : ProtocolJson.ToToken(value);

    private static HttpResponseMessage JsonResponse(string body)
        => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };

    /// <summary>去掉事件副本中的 base64 图像内容，保留 *_Len 与其余全部字段。</summary>
    private static JObject RedactImages(JObject root)
    {
        Walk(root);
        return root;

        static void Walk(JToken node)
        {
            if (node is JObject obj)
            {
                foreach (var key in obj.Properties().Select(p => p.Name).ToList())
                {
                    if (ImageFields.Contains(key, StringComparer.OrdinalIgnoreCase))
                    {
                        obj.Remove(key);
                        continue;
                    }
                    Walk(obj[key]);
                }
            }
            else if (node is JArray array)
            {
                foreach (var item in array) Walk(item);
            }
        }
    }
}
