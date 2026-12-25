using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PlateRecognition.Net481.Models;

// ───────────────────────── 3.1 车牌识别结果推送 ─────────────────────────

public sealed class PlatePushRequest
{
    [JsonProperty("AlarmInfoPlate")]
    public AlarmInfoPlate? AlarmInfoPlate { get; set; }
}

public sealed class AlarmInfoPlate
{
    /// <summary>默认通道号（文档为字符串，部分固件示例为数字）。</summary>
    [JsonConverter(typeof(FlexibleStringConverter))]
    public string? Channel { get; set; }

    public string? DeviceName { get; set; }
    public string? Ipaddr { get; set; }

    [JsonProperty("serialno")]
    public object? SerialNo { get; set; }

    [JsonProperty("rule_id")]
    public int? RuleId { get; set; }

    [JsonProperty("user_data")]
    public object? UserData { get; set; }

    [JsonProperty("oemserialno")]
    public string? OemSerialNo { get; set; }

    public PlateResultEnvelope? Result { get; set; }

    [JsonExtensionData]
    public IDictionary<string, JToken>? ExtensionData { get; set; }
}

public sealed class PlateResultEnvelope
{
    [JsonProperty("PlateResult")]
    public PlateResult? PlateResult { get; set; }
}

public sealed class PlateResult
{
    public double? Bright { get; set; }
    public double? CarBright { get; set; }
    public double? CarColor { get; set; }
    public double? ColorType { get; set; }
    public double? ColorValue { get; set; }
    public double? Confidence { get; set; }
    public int? Direction { get; set; }
    public string? License { get; set; }
    public string? ImagePath { get; set; }

    /// <summary>识别大图，base64。事件存储与日志中只保留长度摘要，不保存图像原文。</summary>
    public string? ImageFile { get; set; }
    public long? ImageFileLen { get; set; }

    /// <summary>车牌小图，base64。</summary>
    public string? ImageFragmentFile { get; set; }
    public long? ImageFragmentFileLen { get; set; }

    [JsonProperty("car_location")]
    public RectEnvelope? CarLocation { get; set; }

    [JsonProperty("car_brand")]
    public CarBrand? CarBrand { get; set; }

    /// <summary>车辆特征码；示例中出现字符串或布尔值，保留原始 JSON。</summary>
    [JsonProperty("feature_code")]
    public object? FeatureCode { get; set; }

    [JsonProperty("clean_time")]
    public double? CleanTime { get; set; }

    [JsonProperty("is_danger")]
    public int? IsDanger { get; set; }

    [JsonProperty("license_ext_type")]
    public int? LicenseExtType { get; set; }

    public RectEnvelope? Location { get; set; }

    [JsonProperty("timeStamp")]
    public TimeStampEnvelope? TimeStamp { get; set; }

    [JsonProperty("timeUsed")]
    public double? TimeUsed { get; set; }

    public int? TriggerType { get; set; }
    public int? Type { get; set; }

    /// <summary>识别结果车牌 ID，回给相机时必须保持原值与原 JSON 类型。</summary>
    [JsonProperty("plateid")]
    public object? PlateId { get; set; }

    [JsonProperty("is_fake_plate")]
    public int? IsFakePlate { get; set; }

    [JsonProperty("plate_distance")]
    public double? PlateDistance { get; set; }

    [JsonProperty("plate_true_width")]
    public object? PlateTrueWidth { get; set; }

    [JsonProperty("isoffline")]
    public int? IsOffline { get; set; }

    public List<GioOut>? Gioouts { get; set; }
    public List<PlateItem>? Plates { get; set; }

    [JsonProperty("begin_time")]
    public long? BeginTime { get; set; }

    [JsonProperty("end_time")]
    public long? EndTime { get; set; }

    [JsonProperty("start_time")]
    public long? StartTime { get; set; }

    [JsonProperty("unique_id")]
    public string? UniqueId { get; set; }

    [JsonProperty("event_channel")]
    public int? EventChannel { get; set; }

    [JsonProperty("record_uuid")]
    public object? RecordUuid { get; set; }

    [JsonExtensionData]
    public IDictionary<string, JToken>? ExtensionData { get; set; }
}

public sealed class RectEnvelope
{
    [JsonProperty("RECT")]
    public Rect? Rect { get; set; }
}

public sealed class Rect
{
    public double? Bottom { get; set; }
    public double? Left { get; set; }
    public double? Right { get; set; }
    public double? Top { get; set; }
}

public sealed class CarBrand
{
    public int? Brand { get; set; }
    public int? Year { get; set; }
    public int? Type { get; set; }
}

/// <summary>
/// 识别时间。读取时兼容协议 Timeval 对象、Unix 秒/毫秒和日期时间字符串；
/// 写入事件时统一为 UTC Unix 毫秒（13 位整数）。
/// </summary>
[JsonConverter(typeof(FlexibleTimeStampConverter))]
public sealed class TimeStampEnvelope
{
    [JsonProperty("Timeval")]
    public Timeval? Timeval { get; set; }

    /// <summary>规范化后的 Unix 毫秒时间戳，由转换器读取时写入。</summary>
    [JsonIgnore]
    public long? UnixMilliseconds { get; set; }
}

public sealed class Timeval
{
    public int? Decday { get; set; }
    public int? Dechour { get; set; }
    public int? Decmin { get; set; }
    public int? Decmon { get; set; }
    public int? Decsec { get; set; }
    public int? Decyear { get; set; }
    public long? Sec { get; set; }
    public long? Usec { get; set; }
}

public sealed class GioOut
{
    /// <summary>IO OUT 序号；示例中存在 "0" 与 0 两种形态。</summary>
    [JsonConverter(typeof(FlexibleStringConverter))]
    public string? Ionum { get; set; }

    public int? Ctrltype { get; set; }
}

public sealed class PlateItem
{
    public int? Color { get; set; }
    public string? ImageFragmentFile { get; set; }
    public long? ImageFragmentFileLen { get; set; }
    public string? BinImageFile { get; set; }
    public long? BinImageFileLen { get; set; }
    public string? License { get; set; }
    public int? PlateWidth { get; set; }
    public Rect? Pos { get; set; }
    public int? Type { get; set; }

    [JsonExtensionData]
    public IDictionary<string, JToken>? ExtensionData { get; set; }
}

// ───────────────────────── 3.2 IO 输入触发 ─────────────────────────

public sealed class GioInPushRequest
{
    [JsonProperty("AlarmGioIn")]
    public AlarmGioIn? AlarmGioIn { get; set; }
}

public sealed class AlarmGioIn
{
    public string? DeviceName { get; set; }
    public string? Ipaddr { get; set; }
    public GioInResultEnvelope? Result { get; set; }

    [JsonProperty("serialno")]
    public object? SerialNo { get; set; }

    [JsonExtensionData]
    public IDictionary<string, JToken>? ExtensionData { get; set; }
}

public sealed class GioInResultEnvelope
{
    public TriggerResult? TriggerResult { get; set; }
}

public sealed class TriggerResult
{
    /// <summary>触发源：0~3 对应 IO 输入 1~4，4 为 TCP 触发。</summary>
    public int? Source { get; set; }
    public int? Value { get; set; }
}

// ───────────────────────── 3.3 串口数据推送 ─────────────────────────

public sealed class SerialDataPushRequest
{
    [JsonProperty("SerialData")]
    public SerialDataMessage? SerialData { get; set; }
}

public sealed class SerialDataMessage
{
    [JsonConverter(typeof(FlexibleStringConverter))]
    public string? Channel { get; set; }

    [JsonProperty("serialno")]
    public object? SerialNo { get; set; }

    public string? Ipaddr { get; set; }
    public string? DeviceName { get; set; }
    public int? SerialChannel { get; set; }

    /// <summary>串口数据的 base64 文本。</summary>
    public string? Data { get; set; }
    public int? DataLen { get; set; }

    [JsonExtensionData]
    public IDictionary<string, JToken>? ExtensionData { get; set; }
}

// ───────────────────────── 3.4 截图上传 ─────────────────────────

public sealed class TriggerImagePushRequest
{
    public string? Ipaddr { get; set; }

    [JsonProperty("TriggerImage")]
    public TriggerImageData? TriggerImage { get; set; }
}

public sealed class TriggerImageData
{
    public string? ImageFile { get; set; }
    public long? ImageFileLen { get; set; }

    [JsonExtensionData]
    public IDictionary<string, JToken>? ExtensionData { get; set; }
}

// ───────────────────────── 3.5 道闸状态通知 ─────────────────────────

public sealed class BarrierGateStatusPushRequest
{
    [JsonConverter(typeof(FlexibleStringConverter))]
    public string? Channel { get; set; }
    public string? Cmd { get; set; }
    public string? DeviceName { get; set; }
    public string? Ipaddr { get; set; }
    public BarrierGateStatusResultEnvelope? Result { get; set; }

    [JsonProperty("serialno")]
    public object? SerialNo { get; set; }

    [JsonExtensionData]
    public IDictionary<string, JToken>? ExtensionData { get; set; }
}

public sealed class BarrierGateStatusResultEnvelope
{
    [JsonProperty("connect_status")]
    public int? ConnectStatus { get; set; }

    public int? Enable { get; set; }

    [JsonProperty("gate_ctrl_id")]
    public int? GateCtrlId { get; set; }

    [JsonProperty("gate_status")]
    public int? GateStatus { get; set; }
}

// ───────────────────────── 3.6 设备注册 / 心跳 / comet ─────────────────────────

public sealed class HeartbeatRequest
{
        [JsonProperty("device_name")]
    public string? DeviceName { get; set; }

        [JsonProperty("ipaddr")]
    public string? Ipaddr { get; set; }

        [JsonProperty("port")]
    public string? Port { get; set; }

        [JsonProperty("user_name")]
    public string? UserName { get; set; }

    /// <summary>设备登录口令。仅用于协议绑定，永不写入日志或事件存储。</summary>
        [JsonProperty("pass_wd")]
    public string? PassWd { get; set; }

        [JsonProperty("serialno")]
    public string? SerialNo { get; set; }

        [JsonProperty("channel_num")]
    public string? ChannelNum { get; set; }
}

// ───────────────────────── 3.7.5.2 白名单回复 ─────────────────────────

public sealed class WhiteListReplyRequest
{
    [JsonProperty("white_list_replay_operate")]
    public WhiteListReplyMessage? WhiteListReplayOperate { get; set; }
}

public sealed class WhiteListReplyMessage
{
    [JsonProperty("msg_id")]
    public long? MsgId { get; set; }
    public int? Status { get; set; }
}

// ───────────────────────── LCD / 广告类命令的执行结果回调 ─────────────────────────

public sealed class DeviceAdReplyRequest
{
    public int? Code { get; set; }
    public string? Msg { get; set; }

    /// <summary>设备返回的结果；获取配置时包含 type/module/body 或 ad_config/ad_type。</summary>
    public Dictionary<string, object?>? Result { get; set; }

    [JsonExtensionData]
    public IDictionary<string, JToken>? ExtensionData { get; set; }
}
