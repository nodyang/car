using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PlateRecognition.Api.Models;

/// <summary>命令在设备应答中的位置。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CommandPlacement>))]
public enum CommandPlacement
{
    /// <summary>放入 Response_AlarmInfoPlate 内部，可随车牌推送应答或 comet 心跳应答下发。</summary>
    Nested,
    /// <summary>作为顶层 JSON 原样返回，仅通过 comet 心跳应答下发。</summary>
    TopLevel
}

/// <summary>所有控制命令共有的目标选择字段。</summary>
public abstract class CommandTarget
{
    /// <summary>目标设备：deviceName、ipaddr 或 serialno 任一匹配即可；留空表示任意设备。</summary>
    public string? DeviceName { get; set; }

    /// <summary>目标视频通道号（如 "0"）；留空表示任意通道。comet 心跳不按通道过滤。</summary>
    public string? Channel { get; set; }
}

/// <summary>3.7.1 IO 开闸。</summary>
public sealed class GateOpenRequest : CommandTarget
{
    /// <summary>IO 输出编号，默认 0。</summary>
    [Range(0, 255)]
    public int ChannelNum { get; set; }

    /// <summary>继电器先通后断的延迟，毫秒，默认 500。</summary>
    [Range(0, 600000)]
    public int Delay { get; set; } = 500;
}

/// <summary>3.7.2 串口推送 485 数据。Text 与 DataBase64 必须二选一。</summary>
public sealed class SerialSendRequest : CommandTarget
{
    /// <summary>串口号：0 或 1。</summary>
    [Range(0, 1)]
    public int SerialChannel { get; set; }

    /// <summary>要发送的文本，服务端按 UTF-8 编码后转 base64。</summary>
    public string? Text { get; set; }

    /// <summary>已编码好的 base64 原始字节。与 Text 二选一。</summary>
    public string? DataBase64 { get; set; }
}

/// <summary>3.7.3 触发相机截图。</summary>
public sealed class ScreenshotRequest : CommandTarget
{
    /// <summary>截图上传端口；不填使用相机网页配置的端口。</summary>
    [Range(1, 65535)]
    public int? Port { get; set; }

    /// <summary>截图上传相对路径，如 /devicemanagement/php/receivedeviceinfo.php。</summary>
    public string? SnapImageRelativeUrl { get; set; }

    /// <summary>截图上传绝对地址；相机必须能访问该地址。</summary>
    public string? SnapImageAbsolutelyUrl { get; set; }

    /// <summary>视频通道（X2）：0 拼接视频，1 车头视频。</summary>
    [Range(0, 1)]
    public int? Chnlid { get; set; }
}

/// <summary>3.7.4 手动触发识别。</summary>
public sealed class ManualTriggerRequest : CommandTarget
{
    /// <summary>false 返回 manualTrigger:"ok"；true 返回顶层 {"type":"AVS_TRIGGER"}（仅 comet）。</summary>
    public bool Bare { get; set; }
}

/// <summary>3.7.5 白名单增删。单次最多 5 条。</summary>
public sealed class WhiteListCommandRequest : CommandTarget
{
    /// <summary>0 增加，1 删除。</summary>
    [Range(0, 1)]
    public int OperateType { get; set; }

    /// <summary>设备回调地址（相对路径，以 / 开头）。不填默认 /api/push/whitelist-reply；显式空串则不下发 reply_url。</summary>
    public string? ReplyUrl { get; set; }

    /// <summary>本次下发消息唯一标识，设备回调时原样返回。</summary>
    public long MsgId { get; set; }

    /// <summary>白名单条目，1~5 条。</summary>
    [Required]
    [MinLength(1)]
    [MaxLength(5)]
    public List<WhiteListEntry> WhiteListData { get; set; } = [];
}

/// <summary>单条白名单数据。</summary>
public sealed class WhiteListEntry
{
    /// <summary>车牌（GB2312 语义），长度 7~15；删除时传空串表示清空全部。</summary>
    public string? Plate { get; set; }

    /// <summary>增加时必填：当前名单是否有效，0 否 1 是。</summary>
    [Range(0, 1)]
    public int? Enable { get; set; }

    /// <summary>增加时必填：是否为黑名单，0 否 1 是。</summary>
    [Range(0, 1)]
    public int? NeedAlarm { get; set; }

    /// <summary>生效时间，可选，格式固定 yyyy-MM-dd HH:mm:ss。</summary>
    public string? EnableTime { get; set; }

    /// <summary>过期时间，可选，格式固定 yyyy-MM-dd HH:mm:ss。</summary>
    public string? OverdueTime { get; set; }
}

/// <summary>3.7.6 系统预置语音播报。Text 与 VoiceBase64 二选一。</summary>
public sealed class VoiceRequest : CommandTarget
{
    /// <summary>播报文本，服务端按 UTF-8 编码后转 base64。</summary>
    public string? Text { get; set; }

    /// <summary>已按 UTF-8 或 GBK 编码后转 base64 的语音数据。与 Text 二选一。</summary>
    public string? VoiceBase64 { get; set; }

    /// <summary>语音文件播放间隔。</summary>
    [Range(0, int.MaxValue)]
    public int VoiceInterval { get; set; }

    /// <summary>音量 1~100。</summary>
    [Range(1, 100)]
    public int VoiceVolume { get; set; } = 100;

    /// <summary>0 男声，1 女声。</summary>
    [Range(0, 1)]
    public int VoiceMale { get; set; } = 1;
}

/// <summary>3.7.7 IO 控制。</summary>
public sealed class IoControlRequest : CommandTarget
{
    /// <summary>IO 输出编号 0~3。</summary>
    [Range(0, 3)]
    public int Io { get; set; }

    /// <summary>0 断，1 通，2 先通后断。</summary>
    [Range(0, 2)]
    public int Value { get; set; }

    /// <summary>先通后断的延迟毫秒（0~600000）；Value=2 时必填，其他值不下发。</summary>
    public int? Delay { get; set; }
}

/// <summary>3.7.8.2 设置 LCD 屏显配置（仅 R5D）。修改屏显协议、翻转或尺寸会导致相机重启。</summary>
public sealed class LcdSetConfigRequest : CommandTarget
{
    [Required]
    [MinLength(1)]
    [MaxLength(3)]
    public List<VoiceTimeControl> MediaVoiceTimeCtrl { get; set; } = [];

    [Required]
    [MinLength(1)]
    [MaxLength(3)]
    public List<LedTimeControl> LedBrightTimeCtrl { get; set; } = [];

    /// <summary>屏幕尺寸：1 = 1366x768，2 = 1920x1080。</summary>
    [Range(1, 2)]
    public int ScreenSize { get; set; } = 2;

    /// <summary>文字滚动速度：0 缓慢，1 正常，2 快速。</summary>
    [Range(0, 2)]
    public int TextRollSpeed { get; set; } = 1;

    /// <summary>亮度模式：0 智能调节，1 手动调节，2 关闭。</summary>
    [Range(0, 2)]
    public int LedBrightMode { get; set; } = 1;

    /// <summary>开启风扇的温度阈值。</summary>
    public int FanEnableTemperature { get; set; } = 40;

    /// <summary>控制模式：0 软件控制，1 相机控制，2 脱机时相机控制。</summary>
    [Range(0, 2)]
    public int ControlMode { get; set; } = 2;

    /// <summary>屏显协议，0 = A(VZ)，填 0。</summary>
    [Range(0, 0)]
    public int FactoryMode { get; set; }

    /// <summary>屏幕翻转：0 原始显示，1 上下翻转。</summary>
    [Range(0, 1)]
    public int RotateMode { get; set; }

    /// <summary>结果回调地址；不填自动使用 {机构地址}/api/push/ad-reply，空串则保持为空。</summary>
    public string? ReplyUrl { get; set; }
}

public sealed class VoiceTimeControl
{
    /// <summary>时间段开始，HH:mm:ss，24 点写作 24:00:00。</summary>
    public string TimeBegin { get; set; } = "00:00:00";
    /// <summary>时间段结束，HH:mm:ss。</summary>
    public string TimeEnd { get; set; } = "00:00:00";
    /// <summary>音量等级 0~5，0 静音。</summary>
    [Range(0, 5)]
    public int VoiceLevel { get; set; }
}

public sealed class LedTimeControl
{
    public string TimeBegin { get; set; } = "00:00:00";
    public string TimeEnd { get; set; } = "00:00:00";
    /// <summary>亮度等级 0~5，0 熄屏。</summary>
    [Range(0, 5)]
    public int Level { get; set; }
}

/// <summary>3.7.8.3 获取 LCD 屏显配置。</summary>
public sealed class LcdGetConfigRequest : CommandTarget
{
    /// <summary>结果回调地址；不填自动使用 {机构地址}/api/push/ad-reply，空串则保持为空。</summary>
    public string? ReplyUrl { get; set; }
}

/// <summary>3.7.8.4 / 3.7.8.6 / 3.7.8.7 下发 LCD 广告配置。</summary>
public sealed class LcdSetAdConfigRequest : CommandTarget
{
    /// <summary>0 自定义广告（package_url），1 全屏广告，2 半屏广告（1/2 需 adConfig）。</summary>
    [Range(0, 2)]
    public int AdType { get; set; }

    /// <summary>广告资源包 tar 的下载地址；AdType=0 时必填。</summary>
    public string? PackageUrl { get; set; }

    /// <summary>广告配置对象，结构见协议 3.7.8.4；AdType=1/2 时必填。ad_source 填 local，ad_mode 与 AdType 一致。</summary>
    public Dictionary<string, object?>? AdConfig { get; set; }

    /// <summary>结果回调地址；不填自动使用 {机构地址}/api/push/ad-reply，空串则保持为空。</summary>
    public string? ReplyUrl { get; set; }
}

/// <summary>3.7.8.5 获取 LCD 广告配置。</summary>
public sealed class LcdGetAdConfigRequest : CommandTarget
{
    /// <summary>0 自定义，1 全屏，2 半屏。</summary>
    [Range(0, 2)]
    public int AdType { get; set; }

    /// <summary>结果回调地址；不填自动使用 {机构地址}/api/push/ad-reply，空串则保持为空。</summary>
    public string? ReplyUrl { get; set; }
}

/// <summary>3.7.8.8 ~ 3.7.8.11 控制忙/闲时半屏/全屏显示（需先在广告页面配置好对应场景）。</summary>
public sealed class LcdAdPushRequest : CommandTarget
{
    /// <summary>场景名 base64。常用：忙半屏 YnVzeV9oYWxm、闲半屏 ZnJlZV9oYWxm、闲全屏 ZnVsbF9hZA==、广告 YWQ=。</summary>
    public string SceneName { get; set; } = string.Empty;

    /// <summary>自定义文字数组，每个元素为 UTF-8 文本的 base64，与网页配置一一对应。</summary>
    public List<string>? Custom { get; set; }

    /// <summary>动态二维码内容，最长 128。</summary>
    [StringLength(128)]
    public string? QrcodeText { get; set; }

    /// <summary>剩余车位（UTF-8 文本的 base64），最长 128；部分文档示例放在 custom 中，按设备版本选择。</summary>
    [StringLength(128)]
    public string? ParkingSpaceLeft { get; set; }

    /// <summary>结果回调地址；不填自动使用 {机构地址}/api/push/ad-reply，空串则保持为空。</summary>
    public string? ReplyUrl { get; set; }
}

/// <summary>3.7.9.1 设置自定义 OSD。</summary>
public sealed class OsdCustomRequest : CommandTarget
{
    /// <summary>0 动态叠加（不存 flash），1 静态叠加（存 flash）。</summary>
    [Range(0, 1)]
    public int OsdType { get; set; }

    [Required]
    public OsdUserParams UserOsd { get; set; } = new();

    /// <summary>多行自定义文本，仅高速版本有效；可选。</summary>
    public OsdMultiText? UsrMultiText { get; set; }
}

public sealed class OsdUserParams
{
    [Required]
    [MinLength(1)]
    [MaxLength(4)]
    public List<OsdLine> UserOsdParam { get; set; } = [];

    /// <summary>左上角横坐标 0~100。</summary>
    [Range(0, 100)]
    public int XPos { get; set; }

    /// <summary>左上角纵坐标 0~100。</summary>
    [Range(0, 100)]
    public int YPos { get; set; }
}

public sealed class OsdLine
{
    /// <summary>行号 0~3。</summary>
    [Range(0, 3)]
    public int Id { get; set; }

    /// <summary>0 不显示，1 显示。</summary>
    [Range(0, 1)]
    public int Display { get; set; }

    /// <summary>0 白，1 红，2 蓝，3 绿。</summary>
    [Range(0, 3)]
    public int Color { get; set; } = 0;

    /// <summary>字体大小（从小到大 0~3，示例取 0~3）。</summary>
    [Range(0, 3)]
    public int FrontSize { get; set; }

    /// <summary>文字内容的 base64；解码后最多 30 个汉字或 60 个英文字母。</summary>
    public string Text { get; set; } = string.Empty;
}

public sealed class OsdMultiText
{
    [Range(0, 1)]
    public int Display { get; set; }

    [Range(0, 3)]
    public int Color { get; set; }

    [Range(0, 3)]
    public int FrontSize { get; set; }

    [Range(0, 100)]
    public int XPos { get; set; }

    [Range(0, 100)]
    public int YPos { get; set; }

    [Required]
    [MinLength(1)]
    [MaxLength(8)]
    public List<OsdTextItem> Texts { get; set; } = [];
}

public sealed class OsdTextItem
{
    [Range(0, 1)]
    public int Enable { get; set; }

    /// <summary>文字内容的 base64。</summary>
    public string Text { get; set; } = string.Empty;
}

/// <summary>3.7.9.2 ~ 3.7.9.4 设置图片 OSD（E5 / DV500 / 高速实时拆分均使用该消息，按固件版本提供可选字段）。</summary>
public sealed class OsdPictureRequest : CommandTarget
{
    /// <summary>可选：0 静态，1 动态；不填则不下发 is_dynamic。</summary>
    [Range(0, 1)]
    public int? IsDynamic { get; set; }

    [Required]
    public OsdPictureBody Body { get; set; } = new();
}

public sealed class OsdPictureBody
{
    /// <summary>位置：0 图外上方，1 图外下方，2 图内，3 关闭。</summary>
    [Range(0, 3)]
    public int Pos { get; set; }

    [Required]
    public OsdFont Font { get; set; } = new();

    /// <summary>分隔符：0 空格，1 竖线。</summary>
    [Range(0, 1)]
    public int Separation { get; set; }

    /// <summary>OSD 内容项列表。</summary>
    [Required]
    [MinLength(1)]
    public List<OsdContentItem> Content { get; set; } = [];

    /// <summary>内容显示顺序（元素 id 数组）；可选。</summary>
    public List<int>? ContentOrder { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class OsdFont
{
    public int Color { get; set; }

    /// <summary>字号编码：0 = 16，1 = 24，2 = 32，3 = 48。</summary>
    [Range(0, 3)]
    public int Size { get; set; }
}

public sealed class OsdContentItem
{
    /// <summary>内容 id：0 实时车牌，1 日期，2 时间，3 地点，4 车辆事件，5 车型，6 车标车款，7 车身色，8~10 自定义。</summary>
    [Range(0, 10)]
    public int Id { get; set; }

    [Range(0, 1)]
    public int? Enable { get; set; }

    public int? XPos { get; set; }
    public int? YPos { get; set; }

    [Range(0, 1)]
    public int? MultiLine { get; set; }

    /// <summary>单个配置项，如日期格式 type；可选。</summary>
    public Dictionary<string, object?>? ConfigJson { get; set; }

    /// <summary>多项配置，如日期+时间+星期；可选。</summary>
    public List<Dictionary<string, object?>>? ConfigJsons { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

/// <summary>3.7.10 时间同步。</summary>
public sealed class TimeSyncRequest : CommandTarget
{
    /// <summary>Unix 毫秒时间戳；不填使用服务器当前 UTC 时间。</summary>
    [Range(1, long.MaxValue)]
    public long? Timestamp { get; set; }
}

/// <summary>3.7.11 IO 常开/常闭控制。高/低电平锁定之间切换前必须先解锁（status=0）。</summary>
public sealed class IoLockRequest : CommandTarget
{
    /// <summary>GPIO 输出口，通常 0 或 1。</summary>
    [Range(0, 255)]
    public int IoOut { get; set; }

    /// <summary>0 解锁，1 高电平锁定，2 低电平锁定。</summary>
    [Range(0, 2)]
    public int Status { get; set; }
}

/// <summary>3.7.12 防回退版本控制。</summary>
public sealed class RollbackConfigRequest : CommandTarget
{
    /// <summary>是否开启防回退。</summary>
    public bool ProhibitVersionRollback { get; set; }

    /// <summary>允许升级的最早版本时间，Unix 秒；建议取年月日 00:00:00 对应值。</summary>
    [Range(0, long.MaxValue)]
    public long TimeSeconds { get; set; }
}

/// <summary>3.7.4 附带的 MQTT OSS 参数配置，仅 comet 轮询可下发（顶层）。
/// 字段名遵循协议原始 snake_case。</summary>
public sealed class MqttOssConfigRequest : CommandTarget
{
    public MqttOssCfg Cfg { get; set; } = new();
}

public sealed class MqttOssCfg
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "set_mqtt_cfg";

    [JsonPropertyName("module")]
    public string Module { get; set; } = "MQTT_CONFIG_ALL";

    [JsonPropertyName("body")]
    public MqttOssBody Body { get; set; } = new();
}

public sealed class MqttOssBody
{
    /// <summary>0 不启用，1 启用。</summary>
    [Range(0, 1)]
    public int Enable { get; set; }

    [JsonPropertyName("base_cfg")]
    public MqttBaseCfg BaseCfg { get; set; } = new();

    [JsonPropertyName("oss_cfg")]
    public MqttOssCfgBody OssCfg { get; set; } = new();
}

public sealed class MqttBaseCfg
{
    [JsonPropertyName("server_addr")]
    public string ServerAddr { get; set; } = string.Empty;

    [JsonPropertyName("server_port")]
    [Range(1, 65535)]
    public int ServerPort { get; set; } = 1883;

    [JsonPropertyName("server_username")]
    public string ServerUsername { get; set; } = string.Empty;

    [JsonPropertyName("server_pwd")]
    public string ServerPwd { get; set; } = string.Empty;

    [JsonPropertyName("clientId")]
    public string ClientId { get; set; } = "{sn}";

    [JsonPropertyName("timeout")]
    [Range(1, 3600)]
    public int Timeout { get; set; } = 10;

    [JsonPropertyName("heart_interval")]
    [Range(1, 86400)]
    public int HeartInterval { get; set; } = 30;

    [JsonPropertyName("check_off_line")]
    [Range(0, 1)]
    public int CheckOffLine { get; set; }

    [JsonPropertyName("is_sn")]
    [Range(0, 1)]
    public int IsSn { get; set; }

    /// <summary>1 自建 MQTT，2 阿里物联网。</summary>
    [JsonPropertyName("mqtt_type")]
    [Range(1, 2)]
    public int MqttType { get; set; } = 1;
}

public sealed class MqttOssCfgBody
{
    [JsonPropertyName("oss_id")]
    public int OssId { get; set; } = 1;

    [JsonPropertyName("oss_info")]
    [Required]
    [MinLength(1)]
    public List<MqttOssInfo> OssInfo { get; set; } = [];

    /// <summary>图片存储模式，文档取 "oss"。</summary>
    [JsonPropertyName("pic_mode")]
    public string PicMode { get; set; } = "oss";

    [JsonPropertyName("picture")]
    public MqttPicture Picture { get; set; } = new();
}

public sealed class MqttOssInfo
{
    [JsonPropertyName("oss_addr")]
    public string OssAddr { get; set; } = string.Empty;

    [JsonPropertyName("oss_username")]
    public string OssUsername { get; set; } = string.Empty;

    [JsonPropertyName("oss_pwd")]
    public string OssPwd { get; set; } = string.Empty;

    [JsonPropertyName("oss_bucket")]
    public string OssBucket { get; set; } = string.Empty;

    [JsonPropertyName("oss_id")]
    public int OssId { get; set; } = 1;

    [JsonPropertyName("oss_key")]
    public string OssKey { get; set; } = string.Empty;

    [JsonPropertyName("oss_secret")]
    public string OssSecret { get; set; } = string.Empty;

    [JsonPropertyName("oss_download_addr")]
    public string OssDownloadAddr { get; set; } = string.Empty;
}

public sealed class MqttPicture
{
    [JsonPropertyName("bigpic_enable")]
    [Range(0, 1)]
    public int BigpicEnable { get; set; }

    [JsonPropertyName("smallpic_enable")]
    [Range(0, 1)]
    public int SmallpicEnable { get; set; }
}

/// <summary>通用命令：按协议字段结构直接构造嵌套或顶层 JSON。</summary>
public sealed class RawCommandRequest : CommandTarget
{
    /// <summary>Nested：payload 作为 Response_AlarmInfoPlate 内部字段；TopLevel：payload 作为完整响应对象（仅 comet）。</summary>
    public CommandPlacement Placement { get; set; } = CommandPlacement.Nested;

    /// <summary>命令 JSON 对象，不能为空。</summary>
    [Required]
    public Dictionary<string, object?> Payload { get; set; } = [];

    /// <summary>可选说明，仅用于队列展示与日志。</summary>
    [StringLength(200)]
    public string? Description { get; set; }
}

/// <summary>入队结果。</summary>
public sealed class CommandEnqueueResponse
{
    public string Id { get; set; } = string.Empty;
    public CommandPlacement Placement { get; set; }
    public string? TargetDevice { get; set; }
    public string? TargetChannel { get; set; }
    public string Description { get; set; } = string.Empty;
    public string? ReplyUrl { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public int PendingCount { get; set; }
}

/// <summary>待下发命令视图。</summary>
public sealed class QueuedCommandView
{
    public string Id { get; set; } = string.Empty;
    public CommandPlacement Placement { get; set; }
    public bool RequiresComet { get; set; }
    public string? TargetDevice { get; set; }
    public string? TargetChannel { get; set; }
    public string Description { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public Dictionary<string, object?> Payload { get; set; } = [];
}
