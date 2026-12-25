using System.Web.Http;
using PlateRecognition.Net481.Models;
using PlateRecognition.Net481.Services;

namespace PlateRecognition.Net481.Controllers;

/// <summary>可观测性接口：设备、原始推送事件、命令回执、日志文件检索与实时尾读。</summary>
[RoutePrefix("api")]
public sealed class MonitoringController : ApiController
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
    [HttpGet]
    [Route("events")]
    public ApiResult<EventPage> Events([FromUri] string type = null, [FromUri] string device = null, [FromUri] int limit = 100)
        => ApiResult<EventPage>.Ok(_store.GetEvents(type, device, Clamp(limit, 1, 1000)));

    /// <summary>按事件 ID 查看单条事件。</summary>
    [HttpGet]
    [Route("events/{id:long}")]
    public ApiResult<DeviceEvent> Event(long id)
    {
        if (!_store.TryGetEvent(id, out var item) || item is null)
            throw new ApiException($"未找到事件 {id}，内存环形缓冲可能已将其淘汰。", 404, 404);
        return ApiResult<DeviceEvent>.Ok(item);
    }

    /// <summary>清空内存事件缓冲（不影响日志文件与设备快照），返回清除数量。</summary>
    [HttpDelete]
    [Route("events")]
    public ApiResult<int> ClearEvents()
        => ApiResult<int>.Ok(_store.ClearEvents(), "已清空事件");

    /// <summary>列出已见过的设备（按最近活跃时间倒序）。</summary>
    [HttpGet]
    [Route("devices")]
    public ApiResult<List<DeviceRecord>> Devices()
        => ApiResult<List<DeviceRecord>>.Ok(_store.GetDevices());

    /// <summary>查询白名单与 LCD 命令的设备异步回执（最新在前）。</summary>
    [HttpGet]
    [Route("callbacks")]
    public ApiResult<CallbackPage> Callbacks([FromUri] int limit = 100)
        => ApiResult<CallbackPage>.Ok(_store.GetCallbacks(Clamp(limit, 1, 1000)));

    /// <summary>清空内存回执记录，返回清除数量。</summary>
    [HttpDelete]
    [Route("callbacks")]
    public ApiResult<int> ClearCallbacks()
        => ApiResult<int>.Ok(_store.ClearCallbacks(), "已清空回执");

    /// <summary>按时间范围、级别、关键字检索已落盘的 Serilog 文本日志（最新在前）。</summary>
    [HttpGet]
    [Route("logs")]
    public ApiResult<LogSearchResult> Logs(
        [FromUri] DateTimeOffset? from = null,
        [FromUri] DateTimeOffset? to = null,
        [FromUri] string level = null,
        [FromUri] string contains = null,
        [FromUri] int limit = 200)
        => ApiResult<LogSearchResult>.Ok(_logs.Search(from, to, level, contains, limit));

    /// <summary>读取最新 N 行日志（按时间正序返回），用于控制台 tail -f 的 HTTP 等价物。</summary>
    [HttpGet]
    [Route("logs/tail")]
    public ApiResult<LogSearchResult> Tail([FromUri] int lines = 100)
    {
        var count = Clamp(lines, 1, 2000);
        var found = _logs.Search(null, null, null, null, count);
        found.Lines.Reverse();
        found.MatchedLines = found.Lines.Count;
        return ApiResult<LogSearchResult>.Ok(found);
    }

    /// <summary>运行状态摘要：待发命令数、设备数、事件数、回执数与日志目录。</summary>
    [HttpGet]
    [Route("status")]
    public ApiResult<Dictionary<string, object>> Status()
    {
        var snapshot = _store.GetEvents(null, null, 1);
        var callbacks = _store.GetCallbacks(1);
        var data = new Dictionary<string, object>
        {
            ["pendingCommands"] = _queue.PendingCount,
            ["deviceCount"] = _store.GetDevices().Count,
            ["bufferedEvents"] = snapshot.TotalBuffered,
            ["bufferedCallbacks"] = callbacks.TotalBuffered,
            ["logDirectory"] = _logs.DirectoryPath,
            ["serverTime"] = DateTimeOffset.Now
        };
        return ApiResult<Dictionary<string, object>>.Ok(data);
    }

    private static int Clamp(int value, int min, int max) => Math.Min(max, Math.Max(min, value));
}
