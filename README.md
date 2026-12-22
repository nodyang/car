# 车牌识别一体机 HTTP 推送协议 API

基于《车牌识别一体机 HTTP 推送协议说明文档 1.9.7》实现的 ASP.NET Core Web API，目标框架 `net10.0`。

- 设备侧：接收车牌结果、心跳、comet 轮询、IO、485 串口、抓拍图片、道闸状态、白名单回执与 LCD 回执。
- 控制侧：将协议命令放入内存队列，在设备下一次车牌应答或 comet 轮询时下发。
- 可观测性：Swagger UI、结构化控制台日志、按日滚动文件日志、日志检索接口、事件与设备快照。

## 1. 启动

需要 .NET 10 SDK。项目使用 `Swashbuckle.AspNetCore 10.3.1` 和 `Serilog.AspNetCore 10.0.0`。

```powershell
cd "E:\mesnac\外包项目\车牌识别"
dotnet restore .\PlateRecognition.slnx
dotnet build .\PlateRecognition.slnx --nologo
dotnet run --project .\PlateRecognition.Api --launch-profile http --no-build
```

默认地址（见 [launchSettings.json](PlateRecognition.Api/Properties/launchSettings.json)）：

| 用途 | 地址 |
|---|---|
| Swagger UI | http://localhost:5003/swagger |
| OpenAPI JSON | http://localhost:5003/swagger/v1/swagger.json |
| 运行状态 | http://localhost:5003/api/status |
| 设备推送根路径 | `http://<相机可访问的主机>:5003/api/push` |

需要让局域网中的相机直接访问时，监听所有网卡：

```powershell
dotnet run --project .\PlateRecognition.Api --no-launch-profile --no-build --urls http://0.0.0.0:5003
```

发布：

```powershell
dotnet publish .\PlateRecognition.Api\PlateRecognition.Api.csproj -c Release -o .\publish
.\publish\PlateRecognition.Api.exe --urls http://0.0.0.0:5003
```

## 2. 配置

配置文件：[appsettings.json](PlateRecognition.Api/appsettings.json)，节名 `Protocol`。

| 配置项 | 默认值 | 说明 |
|---|---|---|
| `Protocol:PublicBaseUrl` | 空 | 相机可访问的本服务根地址，例如 `http://192.168.1.106:5003`。为空时按当前请求的 Scheme + Host 动态生成回执地址；经过反向代理时应显式配置。 |
| `Protocol:ContinueOfflinePush` | `true` | 收到 `isoffline=1` 的记录时，回传 `ContinuePushOffline.continue=1` 表示继续补传；设为 `false` 则回传 `0`。 |
| `Protocol:MaxPendingCommands` | `5000` | 内存命令队列容量；满时入队返回 409，需先取走或取消。 |
| `Protocol:MaxStoredEvents` | `1000` | 内存事件与回执的环形缓冲上限；超出后淘汰最旧记录。 |
| `Protocol:LogDirectory` | `logs` | 日志目录；相对路径基于内容根目录，即本项目运行时为 `PlateRecognition.Api\logs`。 |
| `Protocol:LogRawJson` | `true` | 将设备 POST 到 `/api/push/*` 的 JSON 结构、字段名与参数值写入控制台及日志文件；密码掩码、图片 base64 用长度占位符替代。设为 `false` 只保留摘要日志。 |

也可用环境变量覆盖，例如 `Protocol__PublicBaseUrl=http://192.168.1.106:5003`、`Protocol__LogDirectory=D:\logs\plate-api`、`Protocol__LogRawJson=false`。

## 3. 接口总览

### 3.1 设备侧（协议第 3 章）

完整请求示例见 [PlateRecognition.Api.http](PlateRecognition.Api/PlateRecognition.Api.http)。

| 方法 | 路径 | 协议条目 | 说明 |
|---|---|---|---|
| POST | `/api/push/plate` | 3.1 | 在线/离线车牌识别结果。`Response_AlarmInfoPlate.plateid` 按原 JSON 类型回显；在线记录可携带目标匹配的 Nested 命令，离线记录返回 `ContinuePushOffline`。 |
| POST | `/api/push/heartbeat` | 3.6 | `multipart/form-data` 或 `application/x-www-form-urlencoded`。普通心跳返回 `{"code":0,"msg":"ok"}`。`?mode=comet` / `?comet=1` 或请求头 `X-Comet: true` / `X-Device-Mode: comet` 切换为 comet 下发。 |
| POST | `/api/push/comet` | 3.6.1 | 表单字段同心跳，始终按 comet 处理。有 TopLevel 命令时返回该命令的完整 JSON；否则把根键不冲突的 Nested 命令合并进 `Response_AlarmInfoPlate`；无命令返回 `{}`。 |
| POST | `/api/push/gio-in` | 3.2 | IO 输入触发结果，返回 `ProtocolAck`。 |
| POST | `/api/push/serial-data` | 3.3 | 设备上传 RS485 串口数据，返回 `ProtocolAck`。 |
| POST | `/api/push/trigger-image` | 3.4 | 设备主动上传抓拍图片/视频帧，返回 `ProtocolAck`。 |
| POST | `/api/push/barrier-gate` | 3.5 | 道闸控制状态通知，返回 `ProtocolAck`。 |
| POST | `/api/push/whitelist-reply` | 3.7.5.2 | 白名单增删异步回执，读取 `white_list_replay_operate.msg_id` 与 `status`。 |
| POST | `/api/push/ad-reply` | 3.7.8 | LCD 屏显、广告配置、场景控制的异步执行结果，读取 `code`、`msg` 并保留完整 `result`。 |

`ProtocolAck` 为 `{"code":0,"msg":"ok"}`。协议校验错误统一返回 JSON：`{"code":400,"message":"...","errors":{...},"traceId":"..."}`；未处理异常返回 500 与 `traceId`，不向设备暴露内部堆栈。

**车牌识别时间戳：**`AlarmInfoPlate.Result.PlateResult.timeStamp` 接受四种输入，并在事件存储与查询接口中统一成 **13 位 Unix 毫秒整数**：

| 输入形态 | 示例 | 规范化结果 |
|---|---|---|
| 协议 `Timeval` 对象 | `{"Timeval":{"sec":1797816600,"usec":687772}}` | `1797816600687` |
| Unix 毫秒整数 | `1797816600123` | `1797816600123` |
| Unix 秒整数（小于 `100000000000`） | `1797816600` | `1797816600000` |
| 日期时间字符串 | `"2026-12-21 09:30:00"` | `1797816600000` |

无时区的日期时间按东八区（UTC+08:00）解释；带 `Z` 或 `+08:00` 的 ISO 8601 字符串按自带时区换算。非整数、负值、无法解析的字符串或缺少 `sec` 的 `Timeval` 返回 400。`GET /api/logs` 中的 `设备原始 JSON` 行保留设备实际发送的原始写法，不转换时间戳格式。

### 3.2 命令入队（协议 3.7）

所有命令接口接收 JSON，成功返回 `ApiResult<CommandEnqueueResponse>`，其中 `data.id` 为队列命令 ID，响应消息为“已入队，等待设备下一次应答取走”。

公共目标字段：`deviceName` 可填设备名、IP 或序列号（任一匹配）；`channel` 为视频通道字符串。两者为空表示任意设备/通道。comet 下发不按 `channel` 过滤；车牌应答下发要求目标通道匹配（空通道命令可随任意车牌应答下发）。

| 方法 | 路径 | 请求模型 | 下发形态 | 说明 |
|---|---|---|---|---|
| POST | `/api/commands/gate/open` | `GateOpenRequest` | Nested | `info=ok`、`channelNum`、`delay`。 |
| POST | `/api/commands/serial/send` | `SerialSendRequest` | Nested | `serialChannel` 0/1；`text`（UTF-8 自动转 base64 并计算 `dataLen`）与 `dataBase64` 二选一。 |
| POST | `/api/commands/screenshot` | `ScreenshotRequest` | Nested | `port`、`snapImageRelativeUrl`、`snapImageAbsolutelyUrl`、`chnlid`。 |
| POST | `/api/commands/manual-trigger` | `ManualTriggerRequest` | Nested / TopLevel | `bare=false` 下发 `manualTrigger:"ok"`；`bare=true` 下发顶层 `{"type":"AVS_TRIGGER"}`，仅 comet。 |
| POST | `/api/commands/whitelist` | `WhiteListCommandRequest` | Nested | `operateType` 0 增加/1 删除，`msgId`、`whiteListData`（1~5 条）。`replyUrl` 省略时默认 `/api/push/whitelist-reply`；空串不携带回调地址。 |
| POST | `/api/commands/voice/play` | `VoiceRequest` | Nested | `text`（UTF-8 自动转 base64）与 `voiceBase64` 二选一；`voiceInterval`、`voiceVolume` 1~100、`voiceMale` 0/1。 |
| POST | `/api/commands/io/control` | `IoControlRequest` | Nested | `io` 0~3，`value` 0/1/2；`value=2` 时 `delay` 必填。 |
| POST | `/api/commands/lcd/config/set` | `LcdSetConfigRequest` | Nested | `set_ad_voice_config`；要求 `mediaVoiceTimeCtrl`、`ledBrightTimeCtrl`，字段见 Swagger。 |
| POST | `/api/commands/lcd/config/get` | `LcdGetConfigRequest` | Nested | `get_ad_voice_config`，不生成 `body`。 |
| POST | `/api/commands/lcd/ad/set` | `LcdSetAdConfigRequest` | Nested | `adType=0` 自定义广告需 `packageUrl`；`adType=1/2` 需 `adConfig`。 |
| POST | `/api/commands/lcd/ad/get` | `LcdGetAdConfigRequest` | Nested | `adType` 0/1/2。 |
| POST | `/api/commands/lcd/ad/push` | `LcdAdPushRequest` | Nested | `sceneName`（base64，如忙半屏 `YnVzeV9oYWxm`）、`custom`、`qrcodeText`、`parkingSpaceLeft`。 |
| POST | `/api/commands/osd/custom` | `OsdCustomRequest` | Nested | `osdType` 0 动态/1 静态，`userOsd` 1~4 行，可选 `usrMultiText` 1~8 项。 |
| POST | `/api/commands/osd/picture` | `OsdPictureRequest` | Nested | `isDynamic`、`body.font`、`body.content`、`body.contentOrder`；`body` 与 `content` 保留协议扩展字段。 |
| POST | `/api/commands/time/sync` | `TimeSyncRequest` | Nested | `timestamp` 为 Unix 毫秒；不填使用服务器当前时间。 |
| POST | `/api/commands/io/lock` | `IoLockRequest` | Nested | `ioOut`、`status` 0 解锁/1 高电平锁定/2 低电平锁定。 |
| POST | `/api/commands/rollback/config` | `RollbackConfigRequest` | Nested | `prohibitVersionRollback`、`timeSeconds`（Unix 秒）。 |
| POST | `/api/commands/mqtt/oss-config` | `MqttOssConfigRequest` | TopLevel | `SET_MQTT_OSS_CFG`，仅 comet 可取；字段保留协议 snake_case。 |
| POST | `/api/commands/raw` | `RawCommandRequest` | Nested / TopLevel | `placement` 取 `Nested` 或 `TopLevel`，`payload` 为任意非空 JSON 对象，用于扩展未封装命令。 |
| GET | `/api/commands` | — | — | 按入队顺序返回待下发命令。 |
| DELETE | `/api/commands/{id}` | — | — | 取消指定命令；不存在返回 404。 |
| DELETE | `/api/commands` | — | — | 清空队列，`data` 为清除数量。 |

白名单省略 `replyUrl` 时默认 `/api/push/whitelist-reply`；LCD 屏显配置、广告配置、广告场景控制省略 `replyUrl` 时自动填入 `{PublicBaseUrl}/api/push/ad-reply`；显式传空串则保持为空。批量下发时，若后一条 Nested 命令的根键与应答已有键或本次已选命令冲突，则留在队列等待下一次应答。

**队列语义：**队列、设备快照、事件与回执仅保存在进程内存，重启即清空；日志文件持久保存。协议没有应用层 ACK，命令在写入设备 HTTP 应答体时即出队，设备是否执行以回调或后续状态推送为准。需要可靠投递时应在上层增加业务确认与重试。

### 3.3 监控与日志

| 方法 | 路径 | 说明 |
|---|---|---|
| GET | `/api/status` | `pendingCommands`、`deviceCount`、`bufferedEvents`、`bufferedCallbacks`、`logDirectory`、`serverTime`。 |
| GET | `/api/events?type=&device=&limit=100` | 内存事件，最新在前；`type` 为 `plate`、`heartbeat`、`gio_in`、`serial_data`、`trigger_image`、`barrier_gate`；`device` 对设备名/IP/序列号模糊匹配；`limit` 限制在 1~1000。 |
| GET | `/api/events/{id}` | 单条事件；不存在返回 404。 |
| DELETE | `/api/events` | 清空事件缓冲，不影响日志文件和设备快照。 |
| GET | `/api/devices` | 已见设备，含 `isComet`、`remoteAddress`、心跳/推送次数与首末时间。 |
| GET | `/api/callbacks?limit=100` | 白名单/LCD 异步回执，最新在前；`limit` 限制在 1~1000。 |
| DELETE | `/api/callbacks` | 清空回执缓冲。 |
| GET | `/api/logs?from=&to=&level=&contains=&limit=200` | 检索磁盘日志，最新在前；`limit` 限制在 1~2000。 |
| GET | `/api/logs/tail?lines=100` | 最新 N 行，按时间正序；`lines` 限制在 1~2000。 |

日志 API 返回 `data.directory`、`data.scannedFiles`、`data.matchedLines`（命中总数）和 `data.lines`（带文件名的日志行，数量不超过 `limit`）。`level` 接受 `Verbose|Debug|Information|Info|Warning|Error|Fatal` 及三字母缩写 `VRB|DBG|INF|WRN|ERR|FTL`；`from`/`to` 为带时区的 ISO 8601，且 `from` 不得晚于 `to`。

## 4. 日志与脱敏

- 日志通过 Serilog 输出到控制台和按日滚动文件：`logs/plate-api-YYYYMMDD.log`；单文件上限 100 MiB，超出自动滚动，保留 31 个文件，读写共享。
- 行模板：`yyyy-MM-dd HH:mm:ss.fff zzz [级别] [SourceContext] 消息`。
- 每个 HTTP 请求记录方法、路径、状态码、耗时；业务日志记录事件 ID、目标、车牌元数据、命令 ID/类型/目标与下发去向。
- 设备通过 JSON 推送到 `/api/push/*`（`Content-Type` 为 `application/json`、`text/json` 或 `+json`）时，在模型校验前额外输出一行原始报文：

  ```text
  2026-12-21 15:52:32.338 +08:00 [INF] [PlateRecognition.Api.Services.RawJsonLoggingMiddleware] 设备原始 JSON path=/api/push/plate remote=::1 body={"AlarmInfoPlate":{"channel":0,"deviceName":"CAM-A","ipaddr":"192.168.1.50","serialno":"SN-A001","Result":{"PlateResult":{"license":"粤B12345","plateid":"PLT-20261221-0001","isoffline":0,"imagefile":"<base64 omitted: 56 chars>","Confidence":95.5,"type":1}}}}
  ```

  日志保留实际收到的 JSON 结构、键名大小写、对象/数组层级与普通参数值，数值与字符串类型不转换；单行输出，控制台与文件同时可见。`pass_wd`、`passwd`、`password`、`pwd`（大小写不敏感，任意嵌套深度）的值替换为 `***`；`imagefile`、`imagefragmentfile`、`binimagefile` 的值替换为 `<base64 omitted: N chars>`，保留键名与长度线索。非法 JSON 输出 `<invalid JSON: 错误; totalChars=N>` 和最多 4096 字符的原文前缀。
- `/api/push/plate` 另外原样输出收到的请求体（不脱敏、不省略 base64、不限长度，控制台和日志文件均有），行首为 `收到 /api/push/plate 原始请求体`，带 `contentType`、`chars`、`remote` 与 `body=`，用于排查设备实际上报的数据。由 `Protocol:LogRawRequestBody` 控制，默认 `true`；排查完改为 `false` 可关闭（脱敏版 `设备原始 JSON` 行不受影响）。
- 表单心跳、comet 与表单字段仍记录摘要；命令管理接口请求体、`pass_wd`、MQTT/OSS 凭据不以原文写入日志。
- 事件副本对 `imagefile` / `imagefragmentfile` / `binimagefile`（大小写不敏感）递归删除 base64 内容，保留 `*_Len` 等元数据；抓拍图片事件同样脱敏；心跳事件不保存密码字段。设备应答仍按协议携带原始图像/命令数据。

## 5. 代码结构

| 文件 | 职责 |
|---|---|
| [Program.cs](PlateRecognition.Api/Program.cs) | DI、Serilog、Swagger、异常到 JSON 的映射、请求日志中间件。 |
| [ProtocolPushController.cs](PlateRecognition.Api/Controllers/ProtocolPushController.cs) | 设备上送与 comet/车牌应答下发。 |
| [CommandsController.cs](PlateRecognition.Api/Controllers/CommandsController.cs) | 19 类内置协议的入队、查询与取消。 |
| [MonitoringController.cs](PlateRecognition.Api/Controllers/MonitoringController.cs) | 状态、设备、事件、回执、日志接口。 |
| [CommandBuilder.cs](PlateRecognition.Api/Services/CommandBuilder.cs) | camelCase 管理请求到协议 JSON 的转换与参数校验。 |
| [DeviceCommandQueue.cs](PlateRecognition.Api/Services/DeviceCommandQueue.cs) / [CommandModels.cs](PlateRecognition.Api/Models/CommandModels.cs) | 线程安全命令队列与目标匹配、下发。 |
| [DeviceEventStore.cs](PlateRecognition.Api/Services/DeviceEventStore.cs) / [ProtocolModels.cs](PlateRecognition.Api/Models/ProtocolModels.cs) | 设备快照、事件/回执缓冲与设备协议 DTO。 |
| [FlexibleTimeStampConverter.cs](PlateRecognition.Api/Models/FlexibleTimeStampConverter.cs) | `timeStamp` 多格式解析，事件输出统一为 Unix 毫秒。 |
| [PlateLogging.cs](PlateRecognition.Api/Services/PlateLogging.cs) / [FileLogStore.cs](PlateRecognition.Api/Services/FileLogStore.cs) | Serilog 配置及磁盘日志检索。 |
| [RawJsonLoggingMiddleware.cs](PlateRecognition.Api/Services/RawJsonLoggingMiddleware.cs) | 捕获 `/api/push/*` 的 JSON 原文，脱敏后写入控制台与日志文件。 |
| [ProtocolOptions.cs](PlateRecognition.Api/Options/ProtocolOptions.cs) | 运行时选项。 |
| [tests/smoke.ps1](tests/smoke.ps1) | PowerShell 7 端到端冒烟测试，覆盖 126 项断言。 |

协议原文提取文本保存在 [docs/protocol-raw.txt](docs/protocol-raw.txt)，字段实现以原始 PDF 为准。

## 6. 验证

```powershell
dotnet build .\PlateRecognition.slnx --nologo
curl.exe -s http://localhost:5003/api/status
curl.exe -s "http://localhost:5003/api/logs/tail?lines=5"
```

浏览器打开 Swagger，先调用“心跳”或“车牌推送”，再调用“查看待下发命令”“查询最近事件”“查询磁盘日志”核对链路。也可在服务运行时执行端到端冒烟测试（需要 PowerShell 7；脚本会清空内存中的命令、事件和回执缓冲）：

```powershell
pwsh -NoProfile -File .\tests\smoke.ps1
```

测试覆盖全部 19 类命令的协议载荷、参数校验、在线/离线车牌应答、通道定向、三种 comet 触发、multipart 表单、全部设备推送、时间戳多格式解析与规范化、事件/凭据脱敏、原始 JSON 日志结构/参数保留与日志检索、异常状态码；结束时输出 `PASS=126 FAIL=0`。
