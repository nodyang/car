using Microsoft.AspNetCore.Mvc;
using PlateRecognition.Api.Models;
using PlateRecognition.Api.Options;
using PlateRecognition.Api.Services;

namespace PlateRecognition.Api.Controllers;

/// <summary>管理与调试接口：把协议命令放入内存队列，等待设备下一次 HTTP 应答取走。</summary>
[ApiController]
[Route("api/commands")]
[Produces("application/json")]
public sealed class CommandsController : ControllerBase
{
    private readonly DeviceCommandQueue _queue;
    private readonly ProtocolOptions _options;
    private readonly ILogger<CommandsController> _logger;

    public CommandsController(DeviceCommandQueue queue, ProtocolOptions options, ILogger<CommandsController> logger)
    {
        _queue = queue;
        _options = options;
        _logger = logger;
    }

    /// <summary>查看当前待下发命令，按入队顺序排列。</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResult<IReadOnlyList<QueuedCommandView>>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<IReadOnlyList<QueuedCommandView>>> List()
        => Ok(ApiResult<IReadOnlyList<QueuedCommandView>>.Ok(_queue.Snapshot()));

    /// <summary>3.7.1 IO 开闸命令：应答字段 info=ok、channelNum、delay。</summary>
    [HttpPost("gate/open")]
    [ProducesResponseType(typeof(ApiResult<CommandEnqueueResponse>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<CommandEnqueueResponse>> GateOpen([FromBody] GateOpenRequest request)
        => Enqueue(CommandBuilder.GateOpen(request), request);

    /// <summary>3.7.2 串口 485 发送：text 按 UTF-8 转 base64 并计算 dataLen，或直接传 dataBase64。</summary>
    [HttpPost("serial/send")]
    [ProducesResponseType(typeof(ApiResult<CommandEnqueueResponse>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<CommandEnqueueResponse>> SerialSend([FromBody] SerialSendRequest request)
        => Enqueue(CommandBuilder.SerialSend(request), request);

    /// <summary>3.7.3 触发相机抓拍：可指定返回图像地址、端口与视频通道。</summary>
    [HttpPost("screenshot")]
    [ProducesResponseType(typeof(ApiResult<CommandEnqueueResponse>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<CommandEnqueueResponse>> Screenshot([FromBody] ScreenshotRequest request)
        => Enqueue(CommandBuilder.Screenshot(request), request);

    /// <summary>3.7.4 手动触发识别：默认嵌套 manualTrigger=ok；bare=true 使用顶层 AVS_TRIGGER（仅 comet）。</summary>
    [HttpPost("manual-trigger")]
    [ProducesResponseType(typeof(ApiResult<CommandEnqueueResponse>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<CommandEnqueueResponse>> ManualTrigger([FromBody] ManualTriggerRequest request)
        => Enqueue(CommandBuilder.ManualTrigger(request), request);

    /// <summary>3.7.5 白名单增加或删除。回执地址缺省为本服务的 /api/push/whitelist-reply。</summary>
    [HttpPost("whitelist")]
    [ProducesResponseType(typeof(ApiResult<CommandEnqueueResponse>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<CommandEnqueueResponse>> WhiteList([FromBody] WhiteListCommandRequest request)
        => Enqueue(CommandBuilder.WhiteList(request, Origin()), request);

    /// <summary>3.7.6 系统预置语音播报：text 按 UTF-8 转 base64，或直接传 voiceBase64。</summary>
    [HttpPost("voice/play")]
    [ProducesResponseType(typeof(ApiResult<CommandEnqueueResponse>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<CommandEnqueueResponse>> Voice([FromBody] VoiceRequest request)
        => Enqueue(CommandBuilder.Voice(request), request);

    /// <summary>3.7.7 IO 控制：value=0 断开、1 接通、2 先通后断（此时 delay 必填）。</summary>
    [HttpPost("io/control")]
    [ProducesResponseType(typeof(ApiResult<CommandEnqueueResponse>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<CommandEnqueueResponse>> IoControl([FromBody] IoControlRequest request)
        => Enqueue(CommandBuilder.IoControl(request), request);

    /// <summary>3.7.8 LCD 设置屏显配置：set_ad_voice_config，带设备的异步回执地址。</summary>
    [HttpPost("lcd/config/set")]
    [ProducesResponseType(typeof(ApiResult<CommandEnqueueResponse>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<CommandEnqueueResponse>> LcdSetConfig([FromBody] LcdSetConfigRequest request)
        => Enqueue(CommandBuilder.LcdSetConfig(request, Origin()), request);

    /// <summary>3.7.9 LCD 获取屏显配置：get_ad_voice_config，无 body。</summary>
    [HttpPost("lcd/config/get")]
    [ProducesResponseType(typeof(ApiResult<CommandEnqueueResponse>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<CommandEnqueueResponse>> LcdGetConfig([FromBody] LcdGetConfigRequest request)
        => Enqueue(CommandBuilder.LcdGetConfig(request, Origin()), request);

    /// <summary>3.7.10 LCD 设置广告配置：set_ad_config，自定义 / 全屏 / 半屏。</summary>
    [HttpPost("lcd/ad/set")]
    [ProducesResponseType(typeof(ApiResult<CommandEnqueueResponse>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<CommandEnqueueResponse>> LcdSetAdConfig([FromBody] LcdSetAdConfigRequest request)
        => Enqueue(CommandBuilder.LcdSetAdConfig(request, Origin()), request);

    /// <summary>3.7.11 LCD 获取广告配置：get_ad_config。</summary>
    [HttpPost("lcd/ad/get")]
    [ProducesResponseType(typeof(ApiResult<CommandEnqueueResponse>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<CommandEnqueueResponse>> LcdGetAdConfig([FromBody] LcdGetAdConfigRequest request)
        => Enqueue(CommandBuilder.LcdGetAdConfig(request, Origin()), request);

    /// <summary>3.7.12 LCD 广告场景控制：ad_push_message，推送场景名、自定义文字、二维码文本与剩余车位。</summary>
    [HttpPost("lcd/ad/push")]
    [ProducesResponseType(typeof(ApiResult<CommandEnqueueResponse>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<CommandEnqueueResponse>> LcdAdPush([FromBody] LcdAdPushRequest request)
        => Enqueue(CommandBuilder.LcdAdPush(request, Origin()), request);

    /// <summary>3.7.13 自定义 OSD：动态 / 静态文字与 usr_multi_text。</summary>
    [HttpPost("osd/custom")]
    [ProducesResponseType(typeof(ApiResult<CommandEnqueueResponse>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<CommandEnqueueResponse>> OsdCustom([FromBody] OsdCustomRequest request)
        => Enqueue(CommandBuilder.OsdCustom(request), request);

    /// <summary>3.7.14 图片 OSD：AVS_SET_PIC_OSD_PRM。</summary>
    [HttpPost("osd/picture")]
    [ProducesResponseType(typeof(ApiResult<CommandEnqueueResponse>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<CommandEnqueueResponse>> OsdPicture([FromBody] OsdPictureRequest request)
        => Enqueue(CommandBuilder.OsdPicture(request), request);

    /// <summary>3.7.15 时间同步：timestamp 为 Unix 毫秒，未提供时取服务器当前时间。</summary>
    [HttpPost("time/sync")]
    [ProducesResponseType(typeof(ApiResult<CommandEnqueueResponse>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<CommandEnqueueResponse>> TimeSync([FromBody] TimeSyncRequest request)
        => Enqueue(CommandBuilder.TimeSync(request), request);

    /// <summary>IO 锁定控制：SetIoLockStatus，status=0 解锁、1 高电平锁定、2 低电平锁定。</summary>
    [HttpPost("io/lock")]
    [ProducesResponseType(typeof(ApiResult<CommandEnqueueResponse>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<CommandEnqueueResponse>> IoLock([FromBody] IoLockRequest request)
        => Enqueue(CommandBuilder.IoLock(request), request);

    /// <summary>防版本回退配置：SetSoftRollbackCfg。</summary>
    [HttpPost("rollback/config")]
    [ProducesResponseType(typeof(ApiResult<CommandEnqueueResponse>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<CommandEnqueueResponse>> RollbackConfig([FromBody] RollbackConfigRequest request)
        => Enqueue(CommandBuilder.RollbackConfig(request), request);

    /// <summary>MQTT / OSS 参数配置：SET_MQTT_OSS_CFG，仅 comet 轮询可取的顶层命令。</summary>
    [HttpPost("mqtt/oss-config")]
    [ProducesResponseType(typeof(ApiResult<CommandEnqueueResponse>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<CommandEnqueueResponse>> MqttOssConfig([FromBody] MqttOssConfigRequest request)
        => Enqueue(CommandBuilder.MqttOssConfig(request), request);

    /// <summary>原始协议命令：直接提交 JSON 对象，可选择嵌套或顶层；用于覆盖或扩展本服务未封装的字段。</summary>
    [HttpPost("raw")]
    [ProducesResponseType(typeof(ApiResult<CommandEnqueueResponse>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<CommandEnqueueResponse>> Raw([FromBody] RawCommandRequest request)
        => Enqueue(CommandBuilder.Raw(request), request);

    /// <summary>按命令 ID 取消一条尚未下发的命令。</summary>
    [HttpDelete("{id}")]
    [ProducesResponseType(typeof(ApiResult<QueuedCommandView>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiError), StatusCodes.Status404NotFound)]
    public ActionResult<ApiResult<QueuedCommandView>> Cancel(string id)
    {
        if (!_queue.TryRemove(id, out var removed) || removed is null)
            throw new ApiException($"未找到待下发命令 {id}。", StatusCodes.Status404NotFound, 404);
        _logger.LogInformation("取消待下发命令 commandId={CommandId} description={Description} remaining={Remaining}", removed.Id, removed.Description, _queue.PendingCount);
        return Ok(ApiResult<QueuedCommandView>.Ok(removed, "已取消"));
    }

    /// <summary>清空全部待下发命令，返回清除数量。</summary>
    [HttpDelete]
    [ProducesResponseType(typeof(ApiResult<int>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<int>> Clear()
    {
        var count = _queue.Clear();
        _logger.LogInformation("清空待下发命令 count={Count}", count);
        return Ok(ApiResult<int>.Ok(count, "已清空"));
    }

    private ActionResult<ApiResult<CommandEnqueueResponse>> Enqueue(BuiltCommand built, CommandTarget target)
    {
        var origin = Origin();
        ProtocolJson.ReplaceOrigin(built.Payload, origin);
        var replyUrl = built.ReplyUrl?.Replace("{ORIGIN}", origin, StringComparison.OrdinalIgnoreCase);
        var response = _queue.Enqueue(built.Placement, target.DeviceName, target.Channel, built.Payload, built.Description, replyUrl);
        _logger.LogInformation("命令入队 commandId={CommandId} placement={Placement} description={Description} target={Target} channel={Channel} replyUrl={ReplyUrl} pending={Pending}",
            response.Id, response.Placement, response.Description, response.TargetDevice ?? "*", response.TargetChannel ?? "*", response.ReplyUrl ?? "-", response.PendingCount);
        return Ok(ApiResult<CommandEnqueueResponse>.Ok(response, "已入队，等待设备下一次应答取走"));
    }

    private string Origin()
    {
        if (!string.IsNullOrWhiteSpace(_options.PublicBaseUrl))
            return _options.PublicBaseUrl.Trim().TrimEnd('/');
        return $"{Request.Scheme}://{Request.Host}{Request.PathBase}".TrimEnd('/');
    }
}
