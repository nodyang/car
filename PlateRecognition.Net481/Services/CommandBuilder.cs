using System.Globalization;
using System.Text;
using Newtonsoft.Json.Linq;
using PlateRecognition.Net481.Models;

namespace PlateRecognition.Net481.Services;

/// <summary>构造完成的命令：Nested 的 Payload 是 Response_AlarmInfoPlate 内部字段；TopLevel 是完整根对象。</summary>
public sealed class BuiltCommand
{
    public BuiltCommand(CommandPlacement placement, JObject payload, string description, string? replyUrl = null)
    {
        Placement = placement;
        Payload = payload;
        Description = description;
        ReplyUrl = replyUrl;
    }

    public CommandPlacement Placement { get; }
    public JObject Payload { get; }
    public string Description { get; }
    public string? ReplyUrl { get; }
}

/// <summary>把强类型请求翻译为 1.9.7 版 HTTP 推送协议的消息体。</summary>
public static class CommandBuilder
{
    public const string LcdModule = "AD_CONFIG_REQUESTION";
    public const string OsdModule = "AVS_PIC_OSD_MODULE";
    public const string DefaultWhitelistReply = "/api/push/whitelist-reply";
    public const string DefaultAdReplyPath = "/api/push/ad-reply";

    public static BuiltCommand GateOpen(GateOpenRequest request)
    {
        if (request.ChannelNum is < 0 or > 255) throw BadRequest("channelNum 取值 0~255。");
        if (request.Delay is < 0 or > 600000) throw BadRequest("delay 取值 0~600000 毫秒。");
        var payload = new JObject
        {
            ["info"] = "ok",
            ["channelNum"] = request.ChannelNum,
            ["delay"] = request.Delay
        };
        return new BuiltCommand(CommandPlacement.Nested, payload, $"IO 开闸 channelNum={request.ChannelNum} delay={request.Delay}ms");
    }

    public static BuiltCommand SerialSend(SerialSendRequest request)
    {
        if (request.SerialChannel is < 0 or > 1) throw BadRequest("serialChannel 只能是 0 或 1。");
        if ((request.Text is null) == (request.DataBase64 is null))
            throw BadRequest("text 与 dataBase64 必须且只能填写一个。");

        byte[] rawBytes;
        if (request.Text is not null)
            rawBytes = Encoding.UTF8.GetBytes(request.Text);
        else
            rawBytes = DecodeBase64(request.DataBase64!, "dataBase64");

        var item = new JObject
        {
            ["serialChannel"] = request.SerialChannel,
            ["data"] = Convert.ToBase64String(rawBytes),
            ["dataLen"] = rawBytes.Length
        };
        var payload = new JObject
        {
            ["serialData"] = new JArray(item)
        };
        return new BuiltCommand(CommandPlacement.Nested, payload, $"串口 {request.SerialChannel} 发送 {rawBytes.Length} 字节");
    }

    public static BuiltCommand Screenshot(ScreenshotRequest request)
    {
        var hasRelative = !string.IsNullOrWhiteSpace(request.SnapImageRelativeUrl);
        var hasAbsolute = !string.IsNullOrWhiteSpace(request.SnapImageAbsolutelyUrl);
        if (!hasRelative && !hasAbsolute)
            throw BadRequest("snapImageRelativeUrl 与 snapImageAbsolutelyUrl 至少填写一个。");

        var image = new JObject();
        if (request.Port.HasValue)
        {
            if (request.Port is < 1 or > 65535) throw BadRequest("port 取值 1~65535。");
            image["port"] = request.Port.Value;
        }
        if (hasRelative)
        {
            var relative = request.SnapImageRelativeUrl!.Trim();
            if (!relative.StartsWith("/", StringComparison.Ordinal) && !IsHttpUrl(relative) && !relative.StartsWith("{ORIGIN}", StringComparison.OrdinalIgnoreCase))
                throw BadRequest("snapImageRelativeUrl 应以 / 开头。");
            image["snapImageRelativeUrl"] = relative;
        }
        if (hasAbsolute)
        {
            var absolute = request.SnapImageAbsolutelyUrl!.Trim();
            if (!IsHttpUrl(absolute) && !absolute.StartsWith("{ORIGIN}", StringComparison.OrdinalIgnoreCase))
                throw BadRequest("snapImageAbsolutelyUrl 应为 http(s) 绝对地址，或以 {ORIGIN} 开头。");
            image["snapImageAbsolutelyUrl"] = absolute;
        }
        if (request.Chnlid.HasValue)
        {
            if (request.Chnlid is < 0 or > 1) throw BadRequest("chnlid 只能是 0（拼接视频）或 1（车头视频）。");
            image["chnlid"] = request.Chnlid.Value;
        }
        return new BuiltCommand(CommandPlacement.Nested, new JObject { ["TriggerImage"] = image }, "触发相机截图");
    }

    public static BuiltCommand ManualTrigger(ManualTriggerRequest request)
    {
        if (request.Bare)
        {
            return new BuiltCommand(CommandPlacement.TopLevel, new JObject { ["type"] = "AVS_TRIGGER" }, "手动触发识别（顶层 AVS_TRIGGER，仅 comet）");
        }
        return new BuiltCommand(CommandPlacement.Nested, new JObject { ["manualTrigger"] = "ok" }, "手动触发识别");
    }

    public static BuiltCommand WhiteList(WhiteListCommandRequest request, string origin)
    {
        if (request.OperateType is not (0 or 1)) throw BadRequest("operateType 只能是 0（增加）或 1（删除）。");
        if (request.WhiteListData is null || request.WhiteListData.Count is < 1 or > 5)
            throw BadRequest("whiteListData 必须包含 1~5 条记录。");

        var replyUrl = ResolveWhitelistReplyUrl(request.ReplyUrl, origin);
        var data = new JArray();
        for (var i = 0; i < request.WhiteListData.Count; i++)
        {
            var entry = request.WhiteListData[i];
            var prefix = $"whiteListData[{i}]";
            var plate = entry.Plate ?? string.Empty;
            if (request.OperateType == 0)
            {
                if (string.IsNullOrWhiteSpace(plate)) throw BadRequest($"{prefix}.plate 增加时必填。");
                if (plate.Length is < 7 or > 15) throw BadRequest($"{prefix}.plate 长度必须为 7~15 个字符。");
                if (!entry.Enable.HasValue) throw BadRequest($"{prefix}.enable 增加时必填（0/1）。");
                if (!entry.NeedAlarm.HasValue) throw BadRequest($"{prefix}.needAlarm 增加时必填（0/1）。");
                if (entry.Enable is not (0 or 1)) throw BadRequest($"{prefix}.enable 只能是 0 或 1。");
                if (entry.NeedAlarm is not (0 or 1)) throw BadRequest($"{prefix}.needAlarm 只能是 0 或 1。");

                DateTime? enableTime = null;
                DateTime? overdueTime = null;
                if (!string.IsNullOrEmpty(entry.EnableTime))
                    enableTime = ParseProtocolTime(entry.EnableTime, $"{prefix}.enableTime");
                if (!string.IsNullOrEmpty(entry.OverdueTime))
                    overdueTime = ParseProtocolTime(entry.OverdueTime, $"{prefix}.overdueTime");
                if (enableTime.HasValue && overdueTime.HasValue && overdueTime < enableTime)
                    throw BadRequest($"{prefix}.overdueTime 不能早于 enableTime。");

                var item = new JObject
                {
                    ["plate"] = plate,
                    ["enable"] = entry.Enable.Value,
                    ["need_alarm"] = entry.NeedAlarm.Value
                };
                if (enableTime.HasValue) item["enable_time"] = entry.EnableTime;
                if (overdueTime.HasValue) item["overdue_time"] = entry.OverdueTime;
                data.Add(item);
            }
            else
            {
                if (plate.Length > 0 && plate.Length is < 7 or > 15)
                    throw BadRequest($"{prefix}.plate 删除时应为空串（清空全部）或 7~15 个字符。");
                data.Add(new JObject { ["plate"] = plate });
            }
        }

        var operate = new JObject
        {
            ["operate_type"] = request.OperateType
        };
        if (replyUrl is not null) operate["reply_url"] = replyUrl;
        operate["msg_id"] = request.MsgId;
        operate["white_list_data"] = data;

        var payload = new JObject { ["white_list_operate"] = operate };
        var verb = request.OperateType == 0 ? "增加" : "删除";
        return new BuiltCommand(CommandPlacement.Nested, payload,
            $"白名单{verb} {request.WhiteListData.Count} 条 msgId={request.MsgId}", replyUrl);
    }

    public static BuiltCommand Voice(VoiceRequest request)
    {
        if ((request.Text is null) == (request.VoiceBase64 is null))
            throw BadRequest("text 与 voiceBase64 必须且只能填写一个。");
        if (request.VoiceVolume is < 1 or > 100) throw BadRequest("voiceVolume 取值 1~100。");
        if (request.VoiceMale is not (0 or 1)) throw BadRequest("voiceMale 只能是 0（男声）或 1（女声）。");
        if (request.VoiceInterval < 0) throw BadRequest("voiceInterval 不能为负数。");

        string voice = request.Text is not null
            ? Convert.ToBase64String(Encoding.UTF8.GetBytes(request.Text))
            : Convert.ToBase64String(DecodeBase64(request.VoiceBase64!, "voiceBase64"));

        var play = new JObject
        {
            ["type"] = "ps_voice_play",
            ["voice"] = voice,
            ["voice_interval"] = request.VoiceInterval,
            ["voice_volume"] = request.VoiceVolume,
            ["voice_male"] = request.VoiceMale
        };
        return new BuiltCommand(CommandPlacement.Nested, new JObject { ["playserver_json_request"] = play }, "系统预置语音播报");
    }

    public static BuiltCommand IoControl(IoControlRequest request)
    {
        if (request.Io is < 0 or > 3) throw BadRequest("io 取值 0~3。");
        if (request.Value is < 0 or > 2) throw BadRequest("value 只能是 0（断）、1（通）、2（先通后断）。");
        var io = new JObject
        {
            ["io"] = request.Io,
            ["value"] = request.Value
        };
        if (request.Value == 2)
        {
            if (!request.Delay.HasValue) throw BadRequest("value=2 时 delay 必填（0~600000 毫秒）。");
            if (request.Delay is < 0 or > 600000) throw BadRequest("delay 取值 0~600000 毫秒。");
            io["delay"] = request.Delay.Value;
        }
        return new BuiltCommand(CommandPlacement.Nested, new JObject { ["ivs_ioctrl"] = io }, $"IO{request.Io} 控制 value={request.Value}");
    }

    public static BuiltCommand LcdSetConfig(LcdSetConfigRequest request, string origin)
    {
        if (request.MediaVoiceTimeCtrl is null || request.MediaVoiceTimeCtrl.Count is < 1 or > 3)
            throw BadRequest("mediaVoiceTimeCtrl 必须包含 1~3 个时间段。");
        if (request.LedBrightTimeCtrl is null || request.LedBrightTimeCtrl.Count is < 1 or > 3)
            throw BadRequest("ledBrightTimeCtrl 必须包含 1~3 个时间段。");
        if (request.ScreenSize is < 1 or > 2) throw BadRequest("screenSize 只能是 1（1366x768）或 2（1920x1080）。");
        if (request.TextRollSpeed is < 0 or > 2) throw BadRequest("textRollSpeed 取值 0~2。");
        if (request.LedBrightMode is < 0 or > 2) throw BadRequest("ledBrightMode 取值 0~2。");
        if (request.ControlMode is < 0 or > 2) throw BadRequest("controlMode 取值 0~2。");
        if (request.FactoryMode != 0) throw BadRequest("factoryMode 仅支持 0（A(VZ) 屏显协议）。");
        if (request.RotateMode is < 0 or > 1) throw BadRequest("rotateMode 只能是 0 或 1。");

        var voice = new JArray();
        foreach (var item in request.MediaVoiceTimeCtrl)
        {
            ValidateClock(item.TimeBegin, "mediaVoiceTimeCtrl.timeBegin");
            ValidateClock(item.TimeEnd, "mediaVoiceTimeCtrl.timeEnd");
            if (item.VoiceLevel is < 0 or > 5) throw BadRequest("mediaVoiceTimeCtrl.voiceLevel 取值 0~5。");
            voice.Add(new JObject
            {
                ["time_begin"] = item.TimeBegin,
                ["time_end"] = item.TimeEnd,
                ["voice_level"] = item.VoiceLevel
            });
        }
        var led = new JArray();
        foreach (var item in request.LedBrightTimeCtrl)
        {
            ValidateClock(item.TimeBegin, "ledBrightTimeCtrl.timeBegin");
            ValidateClock(item.TimeEnd, "ledBrightTimeCtrl.timeEnd");
            if (item.Level is < 0 or > 5) throw BadRequest("ledBrightTimeCtrl.level 取值 0~5。");
            led.Add(new JObject
            {
                ["time_begin"] = item.TimeBegin,
                ["time_end"] = item.TimeEnd,
                ["level"] = item.Level
            });
        }

        var body = new JObject
        {
            ["media_voice_time_ctrl"] = voice,
            ["led_bright_time_ctrl"] = led,
            ["screen_size"] = request.ScreenSize,
            ["text_roll_speed"] = request.TextRollSpeed,
            ["led_bright_mode"] = request.LedBrightMode,
            ["fan_enable_temprature"] = request.FanEnableTemperature,
            ["control_mode"] = request.ControlMode,
            ["factory_mode"] = request.FactoryMode,
            ["rotate_mode"] = request.RotateMode
        };
        return LcdEnvelope("set_ad_voice_config", body, ResolveLcdReplyUrl(request.ReplyUrl, origin), "设置 LCD 屏显配置");
    }

    public static BuiltCommand LcdGetConfig(LcdGetConfigRequest request, string origin)
    {
        var replyUrl = ResolveLcdReplyUrl(request.ReplyUrl, origin);
        var payload = new JObject
        {
            ["type"] = "get_ad_voice_config",
            ["module"] = LcdModule,
            ["reply_url"] = replyUrl
        };
        return new BuiltCommand(CommandPlacement.Nested, payload, "获取 LCD 屏显配置", replyUrl);
    }

    public static BuiltCommand LcdSetAdConfig(LcdSetAdConfigRequest request, string origin)
    {
        if (request.AdType is < 0 or > 2) throw BadRequest("adType 只能是 0（自定义）、1（全屏）或 2（半屏）。");
        var replyUrl = ResolveLcdReplyUrl(request.ReplyUrl, origin);
        var body = new JObject { ["ad_type"] = request.AdType };

        if (request.AdType == 0)
        {
            if (string.IsNullOrWhiteSpace(request.PackageUrl))
                throw BadRequest("adType=0（自定义配置）时 packageUrl 必填，指向设备可下载的 tar 包。");
        }
        if (!string.IsNullOrWhiteSpace(request.PackageUrl))
        {
            var packageUrl = request.PackageUrl.Trim();
            if (!IsHttpUrl(packageUrl) && !packageUrl.StartsWith("{ORIGIN}", StringComparison.OrdinalIgnoreCase))
                throw BadRequest("packageUrl 应为 http(s) 地址或以 {ORIGIN} 开头。");
            body["package_url"] = packageUrl;
        }
        if (request.AdType is 1 or 2 && (request.AdConfig is null || request.AdConfig.Count == 0))
            throw BadRequest("adType=1/2（全屏/半屏）时 adConfig 必填。");
        if (request.AdConfig is not null)
        {
            var adConfig = ProtocolJson.FromDictionary(request.AdConfig);
            var modeNode = adConfig["ad_mode"];
            if (modeNode is not null
                && modeNode.Type != JTokenType.Null
                && int.TryParse(modeNode.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var mode)
                && mode != request.AdType)
            {
                throw BadRequest($"adConfig.ad_mode={mode} 与 adType={request.AdType} 不一致。");
            }
            body["ad_config"] = adConfig;
        }
        return LcdEnvelope("set_ad_config", body, replyUrl, $"下发 LCD 广告配置 adType={request.AdType}");
    }

    public static BuiltCommand LcdGetAdConfig(LcdGetAdConfigRequest request, string origin)
    {
        if (request.AdType is < 0 or > 2) throw BadRequest("adType 只能是 0、1 或 2。");
        var replyUrl = ResolveLcdReplyUrl(request.ReplyUrl, origin);
        var body = new JObject { ["ad_type"] = request.AdType };
        return LcdEnvelope("get_ad_config", body, replyUrl, $"获取 LCD 广告配置 adType={request.AdType}");
    }

    public static BuiltCommand LcdAdPush(LcdAdPushRequest request, string origin)
    {
        if (string.IsNullOrWhiteSpace(request.SceneName)) throw BadRequest("sceneName 必填，例如 YnVzeV9oYWxm（busy_half）。");
        var scene = DecodeBase64(request.SceneName.Trim(), "sceneName");
        var replyUrl = ResolveLcdReplyUrl(request.ReplyUrl, origin);
        var body = new JObject { ["scene_name"] = request.SceneName.Trim() };
        if (request.Custom is not null)
        {
            var custom = new JArray();
            foreach (var text in request.Custom)
            {
                DecodeBase64(text, "custom");
                custom.Add(text);
            }
            body["custom"] = custom;
        }
        if (!string.IsNullOrEmpty(request.QrcodeText))
        {
            if (request.QrcodeText.Length > 128) throw BadRequest("qrcodeText 最长 128 个字符。");
            body["qrcode_text"] = request.QrcodeText;
        }
        if (!string.IsNullOrEmpty(request.ParkingSpaceLeft))
        {
            if (request.ParkingSpaceLeft.Length > 128) throw BadRequest("parkingSpaceLeft 最长 128 个字符。");
            DecodeBase64(request.ParkingSpaceLeft, "parkingSpaceLeft");
            body["parking_space_left"] = request.ParkingSpaceLeft;
        }
        return LcdEnvelope("ad_push_message", body, replyUrl, $"LCD 场景控制 scene={Encoding.UTF8.GetString(scene)}");
    }

    public static BuiltCommand OsdCustom(OsdCustomRequest request)
    {
        if (request.OsdType is not (0 or 1)) throw BadRequest("osdType 只能是 0（动态）或 1（静态存 flash）。");
        if (request.UserOsd is null) throw BadRequest("userOsd 必填。");
        if (request.UserOsd.UserOsdParam is null || request.UserOsd.UserOsdParam.Count is < 1 or > 4)
            throw BadRequest("userOsd.userOsdParam 必须包含 1~4 行。");
        if (request.UserOsd.XPos is < 0 or > 100 || request.UserOsd.YPos is < 0 or > 100)
            throw BadRequest("userOsd.xPos/yPos 取值 0~100。");

        var lines = new JArray();
        foreach (var line in request.UserOsd.UserOsdParam)
        {
            if (line.Id is < 0 or > 3) throw BadRequest("userOsdParam.id 取值 0~3。");
            if (line.Display is not (0 or 1)) throw BadRequest("userOsdParam.display 只能是 0 或 1。");
            if (line.Color is < 0 or > 3) throw BadRequest("userOsdParam.color 取值 0~3。");
            if (line.FrontSize is < 0 or > 3) throw BadRequest("userOsdParam.frontSize 取值 0~3。");
            var text = ValidateOsdText(line.Text, "userOsdParam.text");
            lines.Add(new JObject
            {
                ["id"] = line.Id,
                ["display"] = line.Display,
                ["color"] = line.Color,
                ["front_size"] = line.FrontSize,
                ["text"] = text
            });
        }
        var userOsd = new JObject
        {
            ["user_osd_param"] = lines,
            ["x_pos"] = request.UserOsd.XPos,
            ["y_pos"] = request.UserOsd.YPos
        };
        var body = new JObject
        {
            ["osd_type"] = request.OsdType,
            ["user_osd"] = userOsd
        };
        if (request.UsrMultiText is not null)
        {
            var multi = request.UsrMultiText;
            if (multi.Texts is null || multi.Texts.Count is < 1 or > 8)
                throw BadRequest("usrMultiText.texts 必须包含 1~8 行。");
            if (multi.Display is not (0 or 1)) throw BadRequest("usrMultiText.display 只能是 0 或 1。");
            if (multi.Color is < 0 or > 3) throw BadRequest("usrMultiText.color 取值 0~3。");
            if (multi.FrontSize is < 0 or > 3) throw BadRequest("usrMultiText.frontSize 取值 0~3。");
            if (multi.XPos is < 0 or > 100 || multi.YPos is < 0 or > 100)
                throw BadRequest("usrMultiText.xPos/yPos 取值 0~100。");
            var texts = new JArray();
            foreach (var item in multi.Texts)
            {
                if (item.Enable is not (0 or 1)) throw BadRequest("usrMultiText.texts[].enable 只能是 0 或 1。");
                texts.Add(new JObject
                {
                    ["enable"] = item.Enable,
                    ["text"] = ValidateOsdText(item.Text, "usrMultiText.texts[].text")
                });
            }
            body["usr_multi_text"] = new JObject
            {
                ["display"] = multi.Display,
                ["color"] = multi.Color,
                ["front_size"] = multi.FrontSize,
                ["x_pos"] = multi.XPos,
                ["y_pos"] = multi.YPos,
                ["texts"] = texts
            };
        }
        var payload = new JObject
        {
            ["set_osd_para"] = "http_set_osd_para",
            ["body"] = body
        };
        return new BuiltCommand(CommandPlacement.Nested, payload, $"设置自定义 OSD osdType={request.OsdType}");
    }

    public static BuiltCommand OsdPicture(OsdPictureRequest request)
    {
        if (request.IsDynamic is not (null or 0 or 1)) throw BadRequest("isDynamic 只能是 0 或 1。");
        if (request.Body is null) throw BadRequest("body 必填。");
        var source = request.Body;
        if (source.Pos is < 0 or > 3) throw BadRequest("body.pos 取值 0~3。");
        if (source.Separation is < 0 or > 1) throw BadRequest("body.separation 只能是 0 或 1。");
        if (source.Content is null || source.Content.Count == 0) throw BadRequest("body.content 至少包含一项。");
        if (source.Font is null) throw BadRequest("body.font 必填。");
        if (source.Font.Size is < 0 or > 3) throw BadRequest("body.font.size 取值 0~3。");

        var content = new JArray();
        foreach (var item in source.Content)
        {
            if (item.Id is < 0 or > 10) throw BadRequest("body.content[].id 取值 0~10。");
            if (item.Enable is not (null or 0 or 1)) throw BadRequest("body.content[].enable 只能是 0 或 1。");
            if (item.MultiLine is not (null or 0 or 1)) throw BadRequest("body.content[].multiLine 只能是 0 或 1。");
            var node = new JObject { ["id"] = item.Id };
            if (item.Enable.HasValue) node["enable"] = item.Enable.Value;
            if (item.XPos.HasValue) node["x_pos"] = item.XPos.Value;
            if (item.YPos.HasValue) node["y_pos"] = item.YPos.Value;
            if (item.MultiLine.HasValue) node["multi_line"] = item.MultiLine.Value;
            if (item.ConfigJson is not null) node["configJson"] = ProtocolJson.FromDictionary(item.ConfigJson);
            if (item.ConfigJsons is not null)
            {
                var list = new JArray();
                foreach (var cfg in item.ConfigJsons)
                    list.Add(ProtocolJson.FromDictionary(cfg));
                node["configJsons"] = list;
            }
            if (item.ExtensionData is not null)
            {
                foreach (var kv in item.ExtensionData)
                    node[kv.Key] = kv.Value.DeepClone();
            }
            content.Add(node);
        }

        var body = new JObject
        {
            ["pos"] = source.Pos,
            ["font"] = new JObject
            {
                ["color"] = source.Font.Color,
                ["size"] = source.Font.Size
            },
            ["separation"] = source.Separation,
            ["content"] = content
        };
        if (source.ContentOrder is not null)
            body["content_order"] = new JArray(source.ContentOrder.Select(i => (object)new JValue(i)).ToArray());
        if (source.ExtensionData is not null)
        {
            foreach (var kv in source.ExtensionData)
                body[kv.Key] = kv.Value.DeepClone();
        }

        var payload = new JObject
        {
            ["module"] = OsdModule,
            ["type"] = "AVS_SET_PIC_OSD_PRM"
        };
        if (request.IsDynamic.HasValue) payload["is_dynamic"] = request.IsDynamic.Value;
        payload["body"] = body;
        return new BuiltCommand(CommandPlacement.Nested, payload, "设置图片 OSD");
    }

    public static BuiltCommand TimeSync(TimeSyncRequest request)
    {
        var timestamp = request.Timestamp ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (timestamp <= 0) throw BadRequest("timestamp 必须为正的 Unix 毫秒时间戳。");
        var payload = new JObject
        {
            ["TimeSync"] = new JObject { ["timestamp"] = timestamp }
        };
        return new BuiltCommand(CommandPlacement.Nested, payload, $"时间同步 timestamp={timestamp}");
    }

    public static BuiltCommand IoLock(IoLockRequest request)
    {
        if (request.IoOut is < 0 or > 255) throw BadRequest("ioOut 取值 0~255。");
        if (request.Status is < 0 or > 2) throw BadRequest("status 只能是 0（解锁）、1（高电平锁定）、2（低电平锁定）。");
        var payload = new JObject
        {
            ["SetIoLockStatus"] = new JObject
            {
                ["ioout"] = request.IoOut,
                ["status"] = request.Status
            }
        };
        return new BuiltCommand(CommandPlacement.Nested, payload, $"IO 锁定控制 ioout={request.IoOut} status={request.Status}");
    }

    public static BuiltCommand RollbackConfig(RollbackConfigRequest request)
    {
        if (request.TimeSeconds < 0) throw BadRequest("timeSeconds 不能为负数。");
        var payload = new JObject
        {
            ["SetSoftRollbackCfg"] = new JObject
            {
                ["prohibit_version_rollback"] = request.ProhibitVersionRollback,
                ["time_seconds"] = request.TimeSeconds
            }
        };
        return new BuiltCommand(CommandPlacement.Nested, payload, $"防回退配置 enabled={request.ProhibitVersionRollback} timeSeconds={request.TimeSeconds}");
    }

    public static BuiltCommand MqttOssConfig(MqttOssConfigRequest request)
    {
        if (request.Cfg is null) throw BadRequest("cfg 必填。");
        if (!string.Equals(request.Cfg.Type, "set_mqtt_cfg", StringComparison.Ordinal)) throw BadRequest("cfg.type 必须为 set_mqtt_cfg。");
        if (!string.Equals(request.Cfg.Module, "MQTT_CONFIG_ALL", StringComparison.Ordinal)) throw BadRequest("cfg.module 必须为 MQTT_CONFIG_ALL。");
        if (request.Cfg.Body is null) throw BadRequest("cfg.body 必填。");
        if (request.Cfg.Body.Enable is not (0 or 1)) throw BadRequest("cfg.body.enable 只能是 0 或 1。");
        if (request.Cfg.Body.BaseCfg is null) throw BadRequest("cfg.body.base_cfg 必填。");
        if (string.IsNullOrWhiteSpace(request.Cfg.Body.BaseCfg.ServerAddr)) throw BadRequest("base_cfg.server_addr 必填。");
        if (request.Cfg.Body.OssCfg is null || request.Cfg.Body.OssCfg.OssInfo is null || request.Cfg.Body.OssCfg.OssInfo.Count == 0)
            throw BadRequest("oss_cfg.oss_info 至少包含一项存储配置。");
        var cfg = ProtocolJson.ToObject(request.Cfg);
        var payload = new JObject
        {
            ["type"] = "SET_MQTT_OSS_CFG",
            ["cfg"] = cfg
        };
        return new BuiltCommand(CommandPlacement.TopLevel, payload, "配置 MQTT OSS 参数（顶层，仅 comet）");
    }

    public static BuiltCommand Raw(RawCommandRequest request)
    {
        if (request.Payload is null || request.Payload.Count == 0) throw BadRequest("payload 不能为空对象。");
        var payload = ProtocolJson.FromDictionary(request.Payload);
        var description = string.IsNullOrWhiteSpace(request.Description) ? "通用命令" : request.Description.Trim();
        return new BuiltCommand(request.Placement, payload, description);
    }

    public static string ResolveWhitelistReplyUrl(string? configured, string origin)
    {
        if (configured is null) return DefaultWhitelistReply;
        var value = configured.Trim();
        if (value.Length == 0) return string.Empty;
        if (!value.StartsWith("/", StringComparison.Ordinal) && !IsHttpUrl(value) && !value.StartsWith("{ORIGIN}", StringComparison.OrdinalIgnoreCase))
            throw BadRequest("replyUrl 应为以 / 开头的相对路径、http(s) 地址或 {ORIGIN} 占位地址。");
        return value;
    }

    public static string ResolveLcdReplyUrl(string? configured, string origin)
    {
        if (configured is null) return origin + DefaultAdReplyPath;
        var value = configured.Trim();
        if (value.Length == 0) return string.Empty;
        if (value.StartsWith("/", StringComparison.Ordinal))
            return origin + value;
        if (IsHttpUrl(value) || value.StartsWith("{ORIGIN}", StringComparison.OrdinalIgnoreCase))
            return value;
        throw BadRequest("replyUrl 应为以 / 开头的相对路径、http(s) 地址或 {ORIGIN} 占位地址。");
    }

    private static BuiltCommand LcdEnvelope(string type, JObject body, string replyUrl, string description)
    {
        var payload = new JObject
        {
            ["type"] = type,
            ["module"] = LcdModule,
            ["reply_url"] = replyUrl,
            ["body"] = body
        };
        return new BuiltCommand(CommandPlacement.Nested, payload, description, string.IsNullOrEmpty(replyUrl) ? null : replyUrl);
    }

    private static DateTime ParseProtocolTime(string value, string field)
    {
        if (value.Length != 19
            || !DateTime.TryParseExact(value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            throw BadRequest($"{field} 必须为固定 19 位格式 yyyy-MM-dd HH:mm:ss。");
        return parsed;
    }

    private static void ValidateClock(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw BadRequest($"{field} 必填，格式 HH:mm:ss。");
        var text = value.Trim();
        var ok = text == "24:00:00"
                 || (text.Length == 8
                     && TimeSpan.TryParseExact(text, @"hh\:mm\:ss", CultureInfo.InvariantCulture, out _));
        if (!ok) throw BadRequest($"{field} 格式应为 HH:mm:ss（结束时间可为 24:00:00）。");
    }

    private static string ValidateOsdText(string? value, string field)
    {
        if (string.IsNullOrEmpty(value)) throw BadRequest($"{field} 必填，且为文本的 base64 编码。");
        var bytes = DecodeBase64(value, field);
        string decoded;
        try { decoded = new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException) { throw BadRequest($"{field} 解码后不是有效的 UTF-8 文本。"); }
        if (decoded.Length > 60) throw BadRequest($"{field} 解码后最多 30 个汉字或 60 个英文字母。");
        return value;
    }

    private static byte[] DecodeBase64(string value, string field)
    {
        try { return Convert.FromBase64String(value); }
        catch (FormatException) { throw BadRequest($"{field} 不是有效的 base64 字符串。"); }
    }

    private static bool IsHttpUrl(string value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    private static ApiException BadRequest(string message) => new(message);
}
