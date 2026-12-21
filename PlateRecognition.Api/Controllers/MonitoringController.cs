using Microsoft.AspNetCore.Mvc;
using PlateRecognition.Api.Models;
using PlateRecognition.Api.Services;

namespace PlateRecognition.Api.Controllers;

/// <summary>可观测性接口：设备、原始推送事件、命令回执、日志文件检索与实时尾读。</summary>
[ApiController]
[Route("api")]
[Produces("application/json")]
public sealed class MonitoringController : ControllerBase
{
    private readonly DeviceEventStore _store;
    private readonly FileLogStore _logs;
    private readonly DeviceCommandQueue _queue;

    public MonitoringController(DeviceEventStore store, FileLogStore logs, DeviceCommandQueue queue)
    {
        _store = store;
        _logs = logs;
        _queue = queue;
    }

    /// <summary>查询最近的内存事件（最新在前）。type 例：plate、gio_in、serial_data、trigger_image、barrier_gate、heartbeat。</summary>
    [HttpGet("events")]
    [ProducesResponseType(typeof(ApiResult<EventPage>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<EventPage>> Events([FromQuery] string? type, [FromQuery] string? device, [FromQuery] int limit = 100)
        => Ok(ApiResult<EventPage>.Ok(_store.GetEvents(type, device, Math.Clamp(limit, 1, 1000))));

    /// <summary>按事件 ID 查看单条事件。</summary>
    [HttpGet("events/{id:long}")]
    [ProducesResponseType(typeof(ApiResult<DeviceEvent>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiError), StatusCodes.Status404NotFound)]
    public ActionResult<ApiResult<DeviceEvent>> Event(long id)
    {
        if (!_store.TryGetEvent(id, out var item) || item is null)
            throw new ApiException($"未找到事件 {id}，内存环形缓冲可能已将其淘汰。", StatusCodes.Status404NotFound, 404);
        return Ok(ApiResult<DeviceEvent>.Ok(item));
    }

    /// <summary>清空内存事件缓冲（不影响日志文件与设备快照），返回清除数量。</summary>
    [HttpDelete("events")]
    [ProducesResponseType(typeof(ApiResult<int>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<int>> ClearEvents()
        => Ok(ApiResult<int>.Ok(_store.ClearEvents(), "已清空事件"));

    /// <summary>列出已见过的设备（按最近活跃时间倒序）。</summary>
    [HttpGet("devices")]
    [ProducesResponseType(typeof(ApiResult<List<DeviceRecord>>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<List<DeviceRecord>>> Devices()
        => Ok(ApiResult<List<DeviceRecord>>.Ok(_store.GetDevices()));

    /// <summary>查询白名单与 LCD 命令的设备异步回执（最新在前）。</summary>
    [HttpGet("callbacks")]
    [ProducesResponseType(typeof(ApiResult<CallbackPage>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<CallbackPage>> Callbacks([FromQuery] int limit = 100)
        => Ok(ApiResult<CallbackPage>.Ok(_store.GetCallbacks(Math.Clamp(limit, 1, 1000))));

    /// <summary>清空内存回执记录，返回清除数量。</summary>
    [HttpDelete("callbacks")]
    [ProducesResponseType(typeof(ApiResult<int>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<int>> ClearCallbacks()
        => Ok(ApiResult<int>.Ok(_store.ClearCallbacks(), "已清空回执"));

    /// <summary>按时间范围、级别、关键字检索已落盘的 Serilog 文本日志（最新在前）。</summary>
    [HttpGet("logs")]
    [ProducesResponseType(typeof(ApiResult<LogSearchResult>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<LogSearchResult>> Logs(
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        [FromQuery] string? level,
        [FromQuery] string? contains,
        [FromQuery] int limit = 200)
        => Ok(ApiResult<LogSearchResult>.Ok(_logs.Search(from, to, level, contains, limit)));

    /// <summary>读取最新 N 行日志（按时间正序返回），用于控制台 tail -f 的 HTTP 等价物。</summary>
    [HttpGet("logs/tail")]
    [ProducesResponseType(typeof(ApiResult<LogSearchResult>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<LogSearchResult>> Tail([FromQuery] int lines = 100)
    {
        var count = Math.Clamp(lines, 1, 2000);
        var found = _logs.Search(null, null, null, null, count);
        found.Lines.Reverse();
        found.MatchedLines = found.Lines.Count;
        return Ok(ApiResult<LogSearchResult>.Ok(found));
    }

    /// <summary>运行状态摘要：待发命令数、设备数、事件数、回执数与日志目录。</summary>
    [HttpGet("status")]
    [ProducesResponseType(typeof(ApiResult<Dictionary<string, object?>>), StatusCodes.Status200OK)]
    public ActionResult<ApiResult<Dictionary<string, object?>>> Status()
    {
        var snapshot = _store.GetEvents(null, null, 1);
        var callbacks = _store.GetCallbacks(1);
        var data = new Dictionary<string, object?>
        {
            ["pendingCommands"] = _queue.PendingCount,
            ["deviceCount"] = _store.GetDevices().Count,
            ["bufferedEvents"] = snapshot.TotalBuffered,
            ["bufferedCallbacks"] = callbacks.TotalBuffered,
            ["logDirectory"] = _logs.DirectoryPath,
            ["serverTime"] = DateTimeOffset.Now
        };
        return Ok(ApiResult<Dictionary<string, object?>>.Ok(data));
    }
}
