# 车牌识别一体机 HTTP 推送 API（.NET Framework 4.8.1 独立版）

按相机协议文档 1.9.7 实现的独立服务，面向 **.NET Framework 4.8.1**。采用 OWIN Web API 2 自宿主，直接运行 EXE 即可监听 HTTP，不依赖 IIS、ASP.NET Core 或 .NET 10。旧的 `PlateRecognition.Api` 项目保持原样，本目录可单独构建、发布和复制到现场电脑。

## 1. 环境与启动

- 运行：Windows + .NET Framework 4.8.1 Runtime。
- 构建：.NET SDK（本项目用当前机器的 SDK 验证）+ 可访问 NuGet 源。`net481` 参考程序集随项目还原，不要求本机安装完整的开发包。
- 默认监听：`http://localhost:5003`，配置在工作目录的 `appsettings.json`。

在仓库根目录执行：

```powershell
dotnet build .\PlateRecognition.Net481\PlateRecognition.Net481.slnx -c Release
.\PlateRecognition.Net481\bin\Release\net481\PlateRecognition.Net481.exe
```

启动后打开：

| 用途 | 地址 |
| --- | --- |
| Swagger UI | http://localhost:5003/swagger/ui/index |
| OpenAPI 文档 | http://localhost:5003/swagger/docs/v1 |
| 快捷入口 | http://localhost:5003/ → 302 `/swagger` → 302 `/swagger/ui/index` |
| 运行状态 | http://localhost:5003/api/status |

命令行临时换地址或端口（`--urls` 优先于配置）：

```powershell
.\PlateRecognition.Net481\bin\Release\net481\PlateRecognition.Net481.exe --urls http://0.0.0.0:5003
```

相机在另一台设备上时，服务必须监听 `0.0.0.0`（或指定网卡），并放行 Windows 防火墙的入站 TCP 端口。相机端“服务器地址”只填电脑的 IPv4/主机名（不带 `http://`、端口或路径），“端口”填 5003；HTTP 推送的监听端口必须与相机端一致。按 `Ctrl+C` 停止服务。

## 2. 配置

编辑输出目录随 EXE 的 `appsettings.json`（源文件在项目根目录，构建时复制），重启生效。

```json
{
  "Urls": "http://localhost:5003",
  "Protocol": {
    "PublicBaseUrl": "",
    "ContinueOfflinePush": true,
    "MaxPendingCommands": 5000,
    "MaxStoredEvents": 1000,
    "LogDirectory": "logs",
    "LogRawJson": true,
    "LogRawRequestBody": true
  }
}
```

| 键 | 默认 | 作用 |
| --- | --- | --- |
| `Urls` | `http://localhost:5003` | 监听地址；也可用 `--urls`、环境变量 `URLS` 或 `ASPNETCORE_URLS`。多个地址以 `;` 分隔。 |
| `Protocol.PublicBaseUrl` | 空 | 下发给相机的绝对回调地址前缀，如 `http://192.168.1.10:5003`。为空时使用当前请求的协议与 Host；相机回复路径保留相对地址。涉及反向代理/NAT 时建议显式配置。命令载荷及回复地址中的 `{ORIGIN}` 占位符会替换为该前缀。 |
| `Protocol.ContinueOfflinePush` | `true` | 离线补传（`isoffline=1`）应答里的 `ContinuePushOffline.continue`；`true` 为 1，让相机继续传下一条。 |
| `Protocol.MaxPendingCommands` | `5000` | 内存待下发命令上限，满时入队返回 HTTP 409。 |
| `Protocol.MaxStoredEvents` | `1000` | 内存事件环形缓冲上限，超出淘汰最旧记录。 |
| `Protocol.LogDirectory` | `logs` | 日志目录；相对路径相对 EXE 所在目录，也可用绝对路径。 |
| `Protocol.LogRawJson` | `true` | 记录设备 JSON 推送的脱敏完整报文，保留字段名、层级、顺序与 `timeStamp` 原始写法。 |
| `Protocol.LogRawRequestBody` | `true` | `/api/push/plate` 在模型绑定前再记录一条脱敏 JSON，便于对照设备实际字段写法。它**不是**不脱敏的明文转储。 |

## 3. 相机接入

设备 → 服务器的接口都支持 UTF-8 JSON；车牌、IO、道闸等应答直接返回协议报文，不包管理接口的 `code/data`。相机示例：

| 相机设置 | 服务器接口 |
| --- | --- |
| 推送车牌识别结果 | `POST /api/push/plate` |
| 推送端口触发信息（外部 IO 输入变化） | `POST /api/push/gio-in` |
| 推送串口数据 | `POST /api/push/serial-data` |
| 普通心跳 / 设备注册 | `POST /api/push/heartbeat` |
| Comet 心跳（取命令、立即再请求） | `POST /api/push/comet`；或 `/api/push/heartbeat?mode=comet`；或请求头 `X-Comet: true` |

帧/视频流截图主动上传、道闸状态、白名单回执、屏显配置回执分别由 `/api/push/trigger-image`、`/api/push/barrier-gate`、`/api/push/whitelist-reply`、`/api/push/ad-reply` 接收。完整有效报文见 [PlateRecognition.Net481.http](PlateRecognition.Net481.http)。

心跳、Comet 使用 `multipart/form-data` 或 `application/x-www-form-urlencoded`，字段为 `device_name, ipaddr, port, user_name, pass_wd, serialno, channel_num`。普通心跳返回 `{"code":0,"msg":"ok"}`，它的应答不携带命令；命令只随 **Comet 心跳**或**下一次车牌推送应答**下发。密码不写入事件或日志。

### 3.1 车牌应答

- `PlateResult.plateid` 无论原值是字符串、整数还是其他 JSON 标量，都按原值、原类型放回 `Response_AlarmInfoPlate.plateid`。
- `isoffline=1` 时另加 `ContinuePushOffline:{plateid,continue}`；`continue=0` 表示停止补传，`1` 表示继续。
- 在线/离线推送都可以带出已入队的嵌套命令；同一次应答可同时包含 `plateid`、开闸、语音等多个字段。
- 只有命令中显式给出 `info:"ok"` 才要求开闸，普通车牌回执不会额外添加 `info`。
- 离线重传可能重复，调用方应按 `plateid` 判重；本项目保存每次收到的事件，不擅自丢事件。

### 3.2 时间戳

设备推送的 `timeStamp` 支持四种写法：

| 输入示例 | 解释 |
| --- | --- |
| `{"Timeval":{"sec":1797816600,"usec":687772}}` | 原协议结构；`dec*` 日历字段可省略，`usec` 精确到微秒，输出取整到毫秒。 |
| `1797816600` / `"1797816600"` | 小于 `100000000000` 的 Unix 整数按**秒**。 |
| `1797816600000` | 其余整数按 **Unix 毫秒**。 |
| `"2026-12-21 09:30:00"`、ISO 8601 等日期字符串 | 不带时区的 `yyyy-MM-dd HH:mm:ss`、`T` 分隔或 `yyyy/MM/dd` 形式按 **UTC+8**；带 `Z`/偏移的 ISO 8601 按显式时区。 |

事件 API（`/api/events`）中统一规范化为 **13 位 Unix 毫秒整数**，上例为 `1797816600000`。设备原始日志/绑定前日志仍显示相机发来的原写法，例如 `"timeStamp":"2026-12-21 09:30:00"`，用于对照排查。非法格式返回 HTTP 400 和字段化错误。

## 4. 管理接口

管理接口请求/响应为 camelCase JSON，成功通常为：

```json
{ "code": 0, "message": "ok", "data": {} }
```

校验失败为 HTTP 400，`code=400`、`message="请求参数校验失败。"`，`errors` 按字段给出原因；未处理异常为 HTTP 500，并返回用于检索日志的 `traceId`。19 种命令请求的字段、默认值和校验规则以 Swagger 与 `.http` 示例为准。

### 4.1 设备推送入口

| 方法与路径 | 说明 |
| --- | --- |
| `POST /api/push/plate` | 车牌识别结果；返回 `Response_AlarmInfoPlate`。 |
| `POST /api/push/gio-in` | IO/TCP 触发信息；返回 `ProtocolAck`。 |
| `POST /api/push/serial-data` | 串口/485 推送；返回 `ProtocolAck`。 |
| `POST /api/push/trigger-image` | 截图/视频帧上传；返回 `ProtocolAck`。事件中只保留字段摘要，不保存 base64。 |
| `POST /api/push/barrier-gate` | 道闸状态通知；返回 `ProtocolAck`。 |
| `POST /api/push/heartbeat` | 普通心跳或 `?mode=comet`。 |
| `POST /api/push/comet` | 强制按 Comet 处理，总是返回业务命令或空对象 `{}`。 |
| `POST /api/push/whitelist-reply` | 白名单操作回执，记录 `msg_id/status`。 |
| `POST /api/push/ad-reply` | 屏显配置读取回执。 |

### 4.2 命令入队

所有入队接口返回 `code=0`、命令 ID、`pending` 数量与提示；`target` 支持按 `deviceName`、`ipaddr`、`serialno` 或组合键匹配（不区分大小写，不填表示不限设备）。`channel` 可定向到相机通道，主要作用于车牌推送带走命令。每次从队列取走即移除；服务重启会丢失尚未下发的内存命令。

| 方法与路径 | 功能 |
| --- | --- |
| `POST /api/commands/gate/open` | IO 开闸（`info:"ok"`、`channelNum`、`delay`）。 |
| `POST /api/commands/serial/send` | 串口发送文本/base64 数据。 |
| `POST /api/commands/screenshot` | 主动让设备截图并上传到指定地址。 |
| `POST /api/commands/manual-trigger` | 手动触发识别；支持嵌套或裸 `AVS_TRIGGER`。 |
| `POST /api/commands/whitelist` | 白名单增加/删除/清空，带 `msgId` 回执关联。 |
| `POST /api/commands/voice/play` | 语音播报（GBK/UTF-8 base64、音量、男女声）。 |
| `POST /api/commands/io/control` | IO 输出控制（断开/接通/先通后断）。 |
| `POST /api/commands/lcd/config/set` | 设置屏显与语音/亮度时段配置。 |
| `POST /api/commands/lcd/config/get` | 读取屏显配置。 |
| `POST /api/commands/lcd/ad/set` | 设置自定义/全屏/半屏广告配置。 |
| `POST /api/commands/lcd/ad/get` | 读取广告配置。 |
| `POST /api/commands/lcd/ad/push` | 推送屏显动态内容（场景、二维码、文字、剩余车位）。 |
| `POST /api/commands/osd/custom` | 设置叠加 OSD 自定义文字。 |
| `POST /api/commands/osd/picture` | 设置图片 OSD 参数。 |
| `POST /api/commands/time/sync` | 时间同步（毫秒 Unix 时间戳）。 |
| `POST /api/commands/io/lock` | IO 常开/常闭锁定。 |
| `POST /api/commands/rollback/config` | 防版本回退配置。 |
| `POST /api/commands/mqtt/oss-config` | 配置 MQTT 与 OSS 上传参数（仅 Comet 顶层命令）。 |
| `POST /api/commands/raw` | 原样下发自定义协议对象，可选 `nested/topLevel`、目标与说明。 |
| `GET /api/commands` | 查看还未取走的命令。 |
| `DELETE /api/commands/{id}` | 取消一条待下发命令；不存在返回 404。 |
| `DELETE /api/commands` | 清空待下发命令。 |

嵌套命令（`placement=nested`，默认）放入 `Response_AlarmInfoPlate` 内，可由下一次车牌应答或 Comet 心跳带走；若队列最前面的匹配命令是顶层命令（如 MQTT/OSS 配置或显式 `topLevel` 的 raw），Comet 心跳一次只返回该条顶层对象。多个嵌套命令仅在根字段不冲突时合并；有冲突的留待后续应答。所有内嵌命令仍调用同一个 `POST /api/commands/...` 入队，由服务按设备应答时机下发。

### 4.3 事件、设备和日志查询

| 方法与路径 | 说明 |
| --- | --- |
| `GET /api/events?type=&device=&limit=100` | 最新在前的设备推送事件；`limit` 限制在 1～1000。`type` 可用 `plate/gio_in/serial_data/trigger_image/barrier_gate/heartbeat` 等；`device` 不区分大小写匹配设备名/IP/序列号/组合键。 |
| `GET /api/events/{id}` | 查看单条事件；不存在 404。 |
| `DELETE /api/events` | 清空内存事件。 |
| `GET /api/devices` | 已通过心跳注册的设备快照与推送/心跳计数。 |
| `GET /api/callbacks?limit=100` | 白名单、屏显回执。 |
| `DELETE /api/callbacks` | 清空内存回执。 |
| `GET /api/logs?from=&to=&level=&contains=&limit=200` | 在日志目录的 `*.log` 文件中检索；`contains` 不区分大小写，可检索中文；`level` 支持 `Info/Warning/Error/Fatal` 等别名；`limit` 为 1～2000，结果最新在前。 |
| `GET /api/logs/tail?lines=100` | 最近 N 行，1～2000，按时间正序；用于实时排查。 |
| `GET /api/status` | 待下发数、设备数、缓存事件/回执数、日志绝对目录、服务器时间。 |

事件对象包含 `id/type/receivedAt/deviceName/ipaddr/serialNo/channel/summary/plateId/isOffline/payload` 等字段。`payload` 是脱敏后的结构化报文（图片字段被移除并保留相邻长度参数，密码字段被移除），不是二进制图片下载接口。命令队列、事件、回执、设备列表都在内存中，重启归零；磁盘日志保留。

## 5. 日志

启动时 Serilog 同时写控制台和滚动文件：

- 文件名 `plate-api-YYYYMMDD.log`，默认位于 EXE 旁 `logs`；按天滚动，保留 31 个文件，单文件最大约 100 MiB，超过后分卷。
- 每行包含本地时间带时区、级别、来源类、消息；异常附堆栈。HTTP 访问日志包含方法、路径、状态码、耗时。
- 设备 JSON 日志保留完整结构、字段名/大小写、层级、数值与字符串的原始 JSON 类型，以及 `timeStamp` 的实际写法；只做紧凑序列化，不截断有效 JSON。
- **图片**：`imagefile`、`imagefragmentfile`、`binimagefile`（不区分大小写，任意嵌套层）的值替换成 `<base64 omitted: N chars>`。
- **密码**：`pass_wd`、`passwd`、`password`、`pwd` 的值替换成 `***`。心跳表单原文不落盘。
- `/api/push/plate` 开启 `LogRawRequestBody` 时，绑定前日志为 `收到 /api/push/plate 原始请求 JSON（已脱敏）...`，`LogRawJson` 的日志为 `设备原始 JSON path=... body=...`。两条都经过同一套字段脱敏。只有无法解析的畸形 JSON 为例外：为定位格式错误会保留最多 4096 字符的**未脱敏**诊断前缀；正常设备报文不会走该分支，排查畸形报文时请先用测试数据。
- 事件、回执、日志检索接口均不返回明文口令或图片 base64。

## 6. 工程结构

```text
PlateRecognition.Net481/
├─ Program.cs                        OWIN 自宿主入口、--urls、Serilog 初始化
├─ Infrastructure/
│  ├─ Startup.cs                     Web API 路由、JSON 格式、Swagger、中间件顺序
│  ├─ SimpleDependencyResolver.cs    控制器/单例服务注册（.NET Framework 4.8.1）
│  ├─ RequestLoggingMiddleware.cs    HTTP 访问日志
│  ├─ SwaggerRedirectMiddleware.cs   / 与 /swagger 快捷跳转
│  ├─ ValidationFilterAttribute.cs   模型校验错误 → ApiError
│  └─ ApiExceptionFilterAttribute.cs 业务/未处理异常 → JSON
├─ Controllers/
│  ├─ ProtocolPushController.cs      相机推送入口与协议应答
│  ├─ CommandsController.cs          19 种命令入队、查询、取消
│  └─ MonitoringController.cs        事件、设备、回执、日志、状态
├─ Models/                           协议 DTO、命令 DTO、时间戳/宽松字符串转换、长度校验
├─ Services/
│  ├─ CommandBuilder.cs              管理请求 → 协议字段映射与业务校验
│  ├─ DeviceCommandQueue.cs          线程安全内存队列与合并规则
│  ├─ DeviceEventStore.cs            设备、事件、回执的内存存储
│  ├─ ProtocolJson.cs                Newtonsoft 配置、JToken 转换、{ORIGIN} 替换
│  ├─ PlateLogging.cs                Serilog 控制台/滚动文件
│  ├─ RawJsonLoggingMiddleware.cs    JSON 推送全文日志与脱敏
│  └─ FileLogStore.cs                日志文件检索
├─ Options/ProtocolOptions.cs
├─ tests/smoke.ps1                   全链路冒烟脚本
├─ PlateRecognition.Net481.http     推送/命令/查询请求样例
├─ PlateRecognition.Net481.slnx
└─ appsettings.json
```

## 7. 验证

```powershell
dotnet build .\PlateRecognition.Net481\PlateRecognition.Net481.slnx -c Release
# 先启动服务；另开一个 PowerShell 7 窗口执行，脚本会清空服务内存中的队列/事件/回执
pwsh -NoProfile -File .\PlateRecognition.Net481\tests\smoke.ps1
```

验证脚本需要 PowerShell 7（使用 `-Form`、`-SkipHttpErrorCheck`），Windows PowerShell 5.1 不支持这些参数。服务须已以 Release EXE 启动并对 `http://localhost:5003` 可访问。

脚本覆盖 19 种命令的字段与校验、取消/清空/404、在线与离线 `plateid` 类型保持、Comet 顶层与嵌套合并、三种 Comet 判定、普通心跳、全部设备推送类型、白名单回执绑定、事件脱敏与过滤、日志全文/API 检索、时间戳多种格式、密码与图片脱敏、根路径跳转等。独立版实测结果见交付说明。
