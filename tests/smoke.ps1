$ErrorActionPreference = 'Stop'
$Base = 'http://localhost:5003'
$script:Pass = 0
$script:Fail = [System.Collections.Generic.List[string]]::new()
$script:LogDir = $null

function Check([bool]$Condition, [string]$Name, [string]$Detail = '') {
    if ($Condition) { $script:Pass++ }
    else { $script:Fail.Add("$Name :: $Detail"); Write-Host "FAIL $Name :: $Detail" }
}

function B64([string]$Text) { [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($Text)) }

function Call {
    param([string]$Method, [string]$Path, $Body = $null, [string]$ContentType = 'application/json; charset=utf-8', $Form = $null)
    $p = @{ Uri = "$Base$Path"; Method = $Method; SkipHttpErrorCheck = $true; UseBasicParsing = $true; TimeoutSec = 15 }
    if ($null -ne $Form) { $p.Form = $Form }
    elseif ($null -ne $Body) {
        $p.ContentType = $ContentType
        $p.Body = if ($Body -is [string]) { $Body } else { $Body | ConvertTo-Json -Depth 30 -Compress }
    }
    $r = Invoke-WebRequest @p
    $text = if ($r.Content -is [byte[]]) { [Text.Encoding]::UTF8.GetString($r.Content) } else { [string]$r.Content }
    $json = $null
    if ($text) { try { $json = $text | ConvertFrom-Json } catch {} }
    [pscustomobject]@{ Status = [int]$r.StatusCode; Text = $text; Json = $json }
}

function GetData([string]$Path) { (Call GET $Path).Json }
function Enqueue([string]$Name, [string]$Path, $Body) {
    $r = Call POST $Path $Body
    Check ($r.Status -eq 200 -and $r.Json.code -eq 0) "enqueue $Name" "status=$($r.Status) body=$($r.Text)"
    $r.Json.data
}

$start = Call GET '/api/status'
Check ($start.Status -eq 200 -and $start.Json.code -eq 0) 'status 200' $start.Text
$script:LogDir = $start.Json.data.logDirectory
Check (-not [string]::IsNullOrWhiteSpace($script:LogDir)) 'status exposes logDirectory'
Check ((Call DELETE '/api/commands').Status -eq 200) 'reset commands'
Check ((Call DELETE '/api/events').Status -eq 200) 'reset events'
Check ((Call DELETE '/api/callbacks').Status -eq 200) 'reset callbacks'

# ---------- enqueue every built-in command ----------
$b64Open = B64 '开门'
$b64Voice = B64 '请通行'
$b64Busy = B64 '欢迎光临'
$b64Left = B64 '剩余车位 12'
$b64Plate = B64 '粤B12345'
$b64Multi = B64 '入口通道'
$ts = 1797829800000L
$epoch = 1797782400L
$bodies = [ordered]@{
    gate = @{ deviceName='CAM-A'; channel='0'; channelNum=1; delay=750 }
    serial = @{ deviceName='CAM-A'; serialChannel=1; text='开门' }
    screenshot = @{ deviceName='CAM-A'; port=8080; snapImageRelativeUrl='/upload/snap'; snapImageAbsolutelyUrl='http://192.168.1.10:8080/upload/snap'; chnlid=1 }
    manual = @{ deviceName='CAM-A'; bare=$false }
    whitelist = @{ deviceName='CAM-A'; operateType=0; msgId=10001; whiteListData=@(@{ plate='粤B12345'; enable=1; needAlarm=0; enableTime='2026-12-21 00:00:00'; overdueTime='2027-12-21 23:59:59' }) }
    voice = @{ deviceName='CAM-A'; text='请通行'; voiceInterval=0; voiceVolume=80; voiceMale=1 }
    ioctl = @{ deviceName='CAM-A'; io=2; value=2; delay=300 }
    lcdset = @{ deviceName='CAM-A'; mediaVoiceTimeCtrl=@(@{timeBegin='00:00:00';timeEnd='08:00:00';voiceLevel=2},@{timeBegin='08:00:00';timeEnd='24:00:00';voiceLevel=1}); ledBrightTimeCtrl=@(@{timeBegin='00:00:00';timeEnd='24:00:00';level=3}); screenSize=2; textRollSpeed=1; ledBrightMode=1; fanEnableTemperature=45; controlMode=2; factoryMode=0; rotateMode=1 }
    lcdget = @{ deviceName='CAM-A' }
    adset = @{ deviceName='CAM-A'; adType=0; packageUrl='http://192.168.1.10/shareFile/res.tar' }
    adget = @{ deviceName='CAM-A'; adType=2 }
    adpush = @{ deviceName='CAM-A'; sceneName='YnVzeV9oYWxm'; custom=@($b64Busy); qrcodeText='https://parking.example/pay?id=42'; parkingSpaceLeft=$b64Left }
    osdcustom = @{ deviceName='CAM-A'; osdType=1; userOsd=@{ xPos=10; yPos=20; userOsdParam=@(@{id=0;display=1;color=1;frontSize=2;text=$b64Plate}) }; usrMultiText=@{display=1;color=3;frontSize=1;xPos=5;yPos=6;texts=@(@{enable=1;text=$b64Multi})} }
    osdpicture = @{ deviceName='CAM-A'; isDynamic=0; body=@{ pos=2; font=@{color=16777215;size=2}; separation=0; content=@(@{id=0;enable=1;xPos=15;yPos=25;multiLine=0;configJson=@{type=1}}); contentOrder=@(0); custom_flag='kept' } }
    timesync = @{ deviceName='CAM-A'; timestamp=$ts }
    iolock = @{ deviceName='CAM-A'; ioOut=1; status=2 }
    rollback = @{ deviceName='CAM-A'; prohibitVersionRollback=$true; timeSeconds=$epoch }
    mqtt = @{ deviceName='CAM-A'; cfg=@{ type='set_mqtt_cfg'; module='MQTT_CONFIG_ALL'; body=@{ enable=1; base_cfg=@{ server_addr='mqtt.example.local'; server_port=1883; server_username='device'; server_pwd='broker-secret'; clientId='{sn}'; timeout=10; heart_interval=30; check_off_line=1; is_sn=1; mqtt_type=1 }; oss_cfg=@{ oss_id=1; oss_info=@(@{oss_addr='oss-cn-shenzhen.aliyuncs.com';oss_username='access-key-id';oss_pwd='oss-secret-key';oss_bucket='plate-images';oss_id=1;oss_key='role-key-id';oss_secret='role-key-secret';oss_download_addr='https://cdn.example.local';}); pic_mode='oss'; picture=@{bigpic_enable=1;smallpic_enable=1} } } } }
    raw = @{ deviceName='CAM-A'; placement='Nested'; payload=@{ custom_probe=@{ enabled=$true; level=3 } }; description='smoke raw nested' }
}
$paths = [ordered]@{
    gate='/api/commands/gate/open'; serial='/api/commands/serial/send'; screenshot='/api/commands/screenshot'; manual='/api/commands/manual-trigger'; whitelist='/api/commands/whitelist'; voice='/api/commands/voice/play'; ioctl='/api/commands/io/control'; lcdset='/api/commands/lcd/config/set'; lcdget='/api/commands/lcd/config/get'; adset='/api/commands/lcd/ad/set'; adget='/api/commands/lcd/ad/get'; adpush='/api/commands/lcd/ad/push'; osdcustom='/api/commands/osd/custom'; osdpicture='/api/commands/osd/picture'; timesync='/api/commands/time/sync'; iolock='/api/commands/io/lock'; rollback='/api/commands/rollback/config'; mqtt='/api/commands/mqtt/oss-config'; raw='/api/commands/raw'
}
$enq = @{}
foreach ($key in $bodies.Keys) { $enq[$key] = Enqueue $key $paths[$key] $bodies[$key] }
$listed = Call GET '/api/commands'
$pending = @($listed.Json.data)
Check ($pending.Count -eq 19) 'queue has all 19 commands' "count=$($pending.Count)"
$origin = 'http://localhost:5003'
Check ($pending[0].payload.info -eq 'ok' -and $pending[0].payload.channelNum -eq 1 -and $pending[0].payload.delay -eq 750) 'gate payload' ($pending[0].payload | ConvertTo-Json -Compress)
Check (@($pending[1].payload.serialData).Count -eq 1 -and $pending[1].payload.serialData[0].data -eq $b64Open -and $pending[1].payload.serialData[0].dataLen -eq 6 -and $pending[1].payload.serialData[0].serialChannel -eq 1) 'serial payload utf8/base64/len' ($pending[1].payload | ConvertTo-Json -Compress)
Check ($pending[2].payload.TriggerImage.port -eq 8080 -and $pending[2].payload.TriggerImage.chnlid -eq 1 -and $pending[2].payload.TriggerImage.snapImageRelativeUrl -eq '/upload/snap') 'screenshot payload' ($pending[2].payload | ConvertTo-Json -Compress)
Check ($pending[3].payload.manualTrigger -eq 'ok' -and -not $pending[3].requiresComet) 'manual nested payload' ($pending[3].payload | ConvertTo-Json -Compress)
$wl = $pending[4].payload.white_list_operate
Check ($wl.operate_type -eq 0 -and $wl.reply_url -eq '/api/push/whitelist-reply' -and $wl.msg_id -eq 10001 -and $wl.white_list_data[0].plate -eq '粤B12345' -and $wl.white_list_data[0].need_alarm -eq 0 -and $wl.white_list_data[0].overdue_time -eq '2027-12-21 23:59:59') 'whitelist payload' ($pending[4].payload | ConvertTo-Json -Depth 8 -Compress)
Check ($pending[5].payload.playserver_json_request.type -eq 'ps_voice_play' -and $pending[5].payload.playserver_json_request.voice -eq $b64Voice -and $pending[5].payload.playserver_json_request.voice_volume -eq 80) 'voice payload' ($pending[5].payload | ConvertTo-Json -Compress)
Check ($pending[6].payload.ivs_ioctrl.io -eq 2 -and $pending[6].payload.ivs_ioctrl.value -eq 2 -and $pending[6].payload.ivs_ioctrl.delay -eq 300) 'io control payload'
Check ($pending[7].payload.type -eq 'set_ad_voice_config' -and $pending[7].payload.module -eq 'AD_CONFIG_REQUESTION' -and $pending[7].payload.reply_url -eq "$origin/api/push/ad-reply" -and $pending[7].payload.body.fan_enable_temprature -eq 45 -and @($pending[7].payload.body.led_bright_time_ctrl).Count -eq 1) 'lcd config set payload' ($pending[7].payload | ConvertTo-Json -Depth 8 -Compress)
Check ($pending[8].payload.type -eq 'get_ad_voice_config' -and $null -eq $pending[8].payload.body -and $pending[8].payload.reply_url -eq "$origin/api/push/ad-reply") 'lcd config get payload'
Check ($pending[9].payload.type -eq 'set_ad_config' -and $pending[9].payload.body.ad_type -eq 0 -and $pending[9].payload.body.package_url -eq 'http://192.168.1.10/shareFile/res.tar') 'lcd ad set payload'
Check ($pending[10].payload.type -eq 'get_ad_config' -and $pending[10].payload.body.ad_type -eq 2) 'lcd ad get payload'
Check ($pending[11].payload.type -eq 'ad_push_message' -and $pending[11].payload.body.scene_name -eq 'YnVzeV9oYWxm' -and $pending[11].payload.body.qrcode_text -eq 'https://parking.example/pay?id=42' -and $pending[11].payload.body.parking_space_left -eq $b64Left -and $pending[11].payload.body.custom[0] -eq $b64Busy) 'lcd ad push payload' ($pending[11].payload | ConvertTo-Json -Depth 8 -Compress)
Check ($pending[12].payload.set_osd_para -eq 'http_set_osd_para' -and $pending[12].payload.body.osd_type -eq 1 -and $pending[12].payload.body.user_osd.user_osd_param[0].front_size -eq 2 -and $pending[12].payload.body.usr_multi_text.texts[0].text -eq $b64Multi) 'osd custom payload' ($pending[12].payload | ConvertTo-Json -Depth 10 -Compress)
Check ($pending[13].payload.module -eq 'AVS_PIC_OSD_MODULE' -and $pending[13].payload.type -eq 'AVS_SET_PIC_OSD_PRM' -and $pending[13].payload.is_dynamic -eq 0 -and $pending[13].payload.body.font.size -eq 2 -and $pending[13].payload.body.content[0].x_pos -eq 15 -and $pending[13].payload.body.custom_flag -eq 'kept' -and @($pending[13].payload.body.content_order).Count -eq 1) 'osd picture payload' ($pending[13].payload | ConvertTo-Json -Depth 10 -Compress)
Check ($pending[14].payload.TimeSync.timestamp -eq $ts) 'time sync payload' "$($pending[14].payload.TimeSync.timestamp)"
Check ($pending[15].payload.SetIoLockStatus.ioout -eq 1 -and $pending[15].payload.SetIoLockStatus.status -eq 2) 'io lock payload'
Check ($pending[16].payload.SetSoftRollbackCfg.prohibit_version_rollback -eq $true -and $pending[16].payload.SetSoftRollbackCfg.time_seconds -eq $epoch) 'rollback payload'
Check ($pending[17].requiresComet -eq $true -and $pending[17].payload.type -eq 'SET_MQTT_OSS_CFG' -and $pending[17].payload.cfg.type -eq 'set_mqtt_cfg' -and $pending[17].payload.cfg.body.base_cfg.server_port -eq 1883 -and $pending[17].payload.cfg.body.oss_cfg.oss_info[0].oss_addr -eq 'oss-cn-shenzhen.aliyuncs.com') 'mqtt top-level payload' ($pending[17].payload | ConvertTo-Json -Depth 12 -Compress)
Check ($pending[18].payload.custom_probe.enabled -eq $true -and $pending[18].payload.custom_probe.level -eq 3) 'raw nested payload'

# ---------- validation and error contracts ----------
$r = Call POST '/api/commands/serial/send' @{ serialChannel=0; text='x'; dataBase64='eA==' }
Check ($r.Status -eq 400 -and $r.Json.code -eq 400 -and $r.Json.message -match '只能填写一个') 'serial mutual exclusion -> 400' $r.Text
$r = Call POST '/api/commands/io/control' @{ io=1; value=2 }
Check ($r.Status -eq 400 -and $r.Json.code -eq 400 -and $r.Json.message -match 'delay') 'io value=2 missing delay -> 400' $r.Text
$r = Call POST '/api/commands/gate/open' @{ channelNum=300 }
Check ($r.Status -eq 400 -and $r.Json.code -eq 400 -and $null -ne $r.Json.errors) 'model validation -> 400 with errors' $r.Text
$r = Call POST '/api/commands/raw' @{ payload=@{} }
Check ($r.Status -eq 400 -and $r.Json.code -eq 400) 'raw empty payload -> 400' $r.Text
$r = Call POST '/api/commands/whitelist' @{ operateType=0; whiteListData=@(@{plate='粤B12345';enable=1}) }
Check ($r.Status -eq 400 -and $r.Json.message -match 'needAlarm') 'whitelist missing needAlarm -> 400' $r.Text
$r = Call POST '/api/commands/time/sync' @{ timestamp=0 }
Check ($r.Status -eq 400 -and $null -ne $r.Json.errors) 'timestamp Range -> 400 with errors' $r.Text
$r = Call DELETE '/api/commands/no-such-id'
Check ($r.Status -eq 404 -and $r.Json.code -eq 404) 'cancel unknown -> 404' $r.Text
$r = Call GET '/api/events/999999'
Check ($r.Status -eq 404 -and $r.Json.code -eq 404) 'event unknown -> 404' $r.Text

# ---------- queue cancellation ----------
$rawId = $enq['raw'].id
$r = Call DELETE "/api/commands/$rawId"
Check ($r.Status -eq 200 -and $r.Json.data.id -eq $rawId) 'cancel specific command' $r.Text
$r = Call DELETE "/api/commands/$rawId"
Check ($r.Status -eq 404) 'second cancel -> 404' $r.Text
$r = Call DELETE '/api/commands'
Check ($r.Status -eq 200 -and $r.Json.data -eq 18) 'clear queue returns removed count 18' $r.Text
Check ((Call GET '/api/status').Json.data.pendingCommands -eq 0) 'queue empty after clear'

# ---------- plate push: online, merged nested commands, targeting ----------
$secretHeartbeat = 'Pa55-Comet-Secret-9871'
$imgBig = 'QUJDREVGR0hJSktMTU5PUFFSU1RVVldYWVo0NTY3ODkwQUJDREVGR0g='
$imgSmall = 'c21hbGwtcGxhdGUtaW1hZ2Utc2VudGluZWwtcXE='
$imgBin = 'YmluYXJ5LXBsYXRlLWltYWdlLXNlbnRpbmVsLXp6'
$gate = Enqueue 'delivery gate' '/api/commands/gate/open' @{ deviceName='CAM-A'; channel='0'; channelNum=1; delay=800 }
$otherChannel = Enqueue 'delivery other channel' '/api/commands/voice/play' @{ deviceName='CAM-A'; channel='1'; text='请通行'; voiceVolume=80; voiceMale=1 }
$rawDelivery = Enqueue 'delivery raw nested' '/api/commands/raw' @{ deviceName='CAM-A'; placement='Nested'; payload=@{ custom_info='extra-field'; nested_obj=@{ n=7 } } }
$topManual = Enqueue 'delivery top manual' '/api/commands/manual-trigger' @{ deviceName='CAM-A'; bare=$true }
Check ($topManual.placement -eq 'TopLevel' -and $topManual.replyUrl -eq $null) 'bare manual trigger is TopLevel'
$plate1 = '{"AlarmInfoPlate":{"channel":0,"deviceName":"CAM-A","ipaddr":"192.168.1.50","serialno":"SN-A001","Result":{"PlateResult":{"license":"粤B12345","plateid":"PLT-20261221-0001","isoffline":0,"imagefile":"' + $imgBig + '","imagefragmentfile":"' + $imgSmall + '","binimagefile":"' + $imgBin + '","Confidence":95.5,"type":1}},"Plates":[{"license":"粤B12345","binimagefile":"' + $imgBin + '"}]}}'
$r = Call POST '/api/push/plate' $plate1
$inner = $r.Json.Response_AlarmInfoPlate
Check ($r.Status -eq 200 -and $inner.plateid -eq 'PLT-20261221-0001' -and $r.Text -match '"plateid":"PLT-20261221-0001"') 'plate #1 echoes string plateid' $r.Text
Check ($inner.info -eq 'ok' -and $inner.channelNum -eq 1 -and $inner.delay -eq 800) 'plate #1 carries targeted gate command' $r.Text
Check ($inner.custom_info -eq 'extra-field' -and $inner.nested_obj.n -eq 7 -and $null -eq $inner.playserver_json_request -and $null -eq $inner.type -and $null -eq $inner.ContinuePushOffline) 'plate #1 merges nested raw, skips other channel and TopLevel' $r.Text
Check ((Call GET '/api/commands').Json.data.Count -eq 2) 'two commands remain after plate #1'

# ---------- offline push: numeric plateid type preserved, ContinuePushOffline ----------
$plate2 = '{"AlarmInfoPlate":{"channel":"0","deviceName":"CAM-A","ipaddr":"192.168.1.50","serialno":"SN-A001","Result":{"PlateResult":{"license":"粤B67890","plateid":987654321012345,"isoffline":1,"type":1}}}}'
$r = Call POST '/api/push/plate' $plate2
$inner = $r.Json.Response_AlarmInfoPlate
Check ($r.Status -eq 200 -and $r.Text -match '"plateid":987654321012345' -and $inner.plateid -eq 987654321012345L) 'offline plateid echoed as number' $r.Text
Check ($null -ne $inner.ContinuePushOffline -and $inner.ContinuePushOffline.continue -eq 1 -and $inner.ContinuePushOffline.plateid -eq 987654321012345L -and $null -eq $inner.playserver_json_request) 'offline response carries ContinuePushOffline and skips channel 1' $r.Text

# ---------- plate timestamp: datetime string, Unix seconds/ms and protocol Timeval normalize to Unix ms ----------
$sampleWithTextTimestamp = @'
{
    "AlarmInfoPlate": {
        "channel": "1",
        "deviceName": "TEST-CAM-01",
        "ipaddr": "172.16.16.10",
        "result": {
            "PlateResult": {
                "license": "鲁B12345",
                "colorType": 1,
                "confidence": 90,
                "timeStamp": "2026-12-21 09:30:00"
            }
        }
    }
}
'@
$r = Call POST '/api/push/plate' $sampleWithTextTimestamp
Check ($r.Status -eq 200 -and $r.Json.Response_AlarmInfoPlate -ne $null) 'plate with datetime string timeStamp accepted' $r.Text
$sampleEvent = @((GetData '/api/events?type=plate&device=TEST-CAM-01&limit=20').data.items) | Select-Object -First 1
Check ($null -ne $sampleEvent -and $sampleEvent.payload.AlarmInfoPlate.result.PlateResult.timeStamp -eq 1797816600000L) 'datetime string timeStamp normalized to Unix milliseconds (+08:00)' ($sampleEvent | ConvertTo-Json -Depth 12 -Compress)

$r = Call POST '/api/push/plate' '{"AlarmInfoPlate":{"channel":"1","deviceName":"TS-SECONDS","ipaddr":"172.16.16.11","result":{"PlateResult":{"license":"鲁B12346","timeStamp":1797816600}}}}'
$secondsEvent = @((GetData '/api/events?type=plate&device=TS-SECONDS&limit=20').data.items) | Select-Object -First 1
Check ($r.Status -eq 200 -and $null -ne $secondsEvent -and $secondsEvent.payload.AlarmInfoPlate.result.PlateResult.timeStamp -eq 1797816600000L) 'Unix seconds timeStamp normalized to milliseconds' "$($r.Text) $($secondsEvent | ConvertTo-Json -Depth 12 -Compress)"

$r = Call POST '/api/push/plate' '{"AlarmInfoPlate":{"channel":"1","deviceName":"TS-MS","ipaddr":"172.16.16.12","result":{"PlateResult":{"license":"鲁B12347","timeStamp":1797816600123}}}}'
$msEvent = @((GetData '/api/events?type=plate&device=TS-MS&limit=20').data.items) | Select-Object -First 1
Check ($r.Status -eq 200 -and $null -ne $msEvent -and $msEvent.payload.AlarmInfoPlate.result.PlateResult.timeStamp -eq 1797816600123L) 'Unix milliseconds timeStamp kept as milliseconds' "$($r.Text) $($msEvent | ConvertTo-Json -Depth 12 -Compress)"

$r = Call POST '/api/push/plate' '{"AlarmInfoPlate":{"channel":"1","deviceName":"TS-TIMEVAL","ipaddr":"172.16.16.13","result":{"PlateResult":{"license":"鲁B12348","timeStamp":{"Timeval":{"decday":21,"dechour":9,"decmin":30,"decmon":12,"decsec":0,"decyear":2026,"sec":1797816600,"usec":687772}}}}}}'
$timevalEvent = @((GetData '/api/events?type=plate&device=TS-TIMEVAL&limit=20').data.items) | Select-Object -First 1
Check ($r.Status -eq 200 -and $null -ne $timevalEvent -and $timevalEvent.payload.AlarmInfoPlate.result.PlateResult.timeStamp -eq 1797816600687L) 'protocol Timeval timeStamp normalized to milliseconds' "$($r.Text) $($timevalEvent | ConvertTo-Json -Depth 12 -Compress)"

$r = Call POST '/api/push/plate' '{"AlarmInfoPlate":{"channel":"1","deviceName":"TS-BAD","result":{"PlateResult":{"license":"鲁B00000","timeStamp":"not-a-time"}}}}'
Check ($r.Status -eq 400 -and $r.Json.code -eq 400) 'invalid timeStamp returns 400 JSON' $r.Text

# ---------- channel 1 plate drains voice command ----------
$r = Call POST '/api/push/plate' @{ alarmInfoPlate=@{ channel='1'; deviceName='CAM-A'; result=@{ plateResult=@{ license='粤B11111'; plateid='PLT-CH1'; isoffline=0 } } } }
$inner = $r.Json.Response_AlarmInfoPlate
Check ($r.Status -eq 200 -and $inner.plateid -eq 'PLT-CH1' -and $inner.playserver_json_request.voice -eq $b64Voice -and $null -eq $inner.info) 'channel 1 receives voice only' $r.Text
Check ((Call GET '/api/commands').Json.data.Count -eq 1) 'only TopLevel manual command remains'

# ---------- plain heartbeat does not drain; auth data redacted ----------
$hb = Call POST '/api/push/heartbeat' $null 'application/x-www-form-urlencoded' @{ device_name='CAM-A'; ipaddr='192.168.1.50'; port='9528'; user_name='admin'; pass_wd=$secretHeartbeat; serialno='SN-A001'; channel_num='0' }
Check ($hb.Status -eq 200 -and $hb.Json.code -eq 0 -and $hb.Json.msg -eq 'ok') 'plain heartbeat ProtocolAck' $hb.Text
Check ((Call GET '/api/commands').Json.data.Count -eq 1) 'plain heartbeat leaves queue untouched'

# ---------- comet: TopLevel first, then Nested (channel ignored), then empty ----------
$hb2 = Call POST '/api/push/heartbeat?mode=comet' $null 'application/x-www-form-urlencoded' @{ device_name='CAM-A'; ipaddr='192.168.1.50'; port='9528'; user_name='admin'; pass_wd=$secretHeartbeat; serialno='SN-A001'; channel_num='0' }
Check ($hb2.Status -eq 200 -and $hb2.Json.type -eq 'AVS_TRIGGER') 'heartbeat mode=comet returns TopLevel AVS_TRIGGER' $hb2.Text
$gateComet = Enqueue 'comet nested gate' '/api/commands/gate/open' @{ deviceName='CAM-A'; channel='99'; channelNum=1; delay=650 }
$hb3 = Call POST '/api/push/comet' $null 'application/x-www-form-urlencoded' @{ device_name='CAM-A'; ipaddr='192.168.1.50'; port='9528'; user_name='admin'; pass_wd=$secretHeartbeat; serialno='SN-A001'; channel_num='777' }
Check ($hb3.Status -eq 200 -and $hb3.Json.Response_AlarmInfoPlate.info -eq 'ok' -and $hb3.Json.Response_AlarmInfoPlate.delay -eq 650) 'comet grants pending nested command regardless of channel' $hb3.Text
$hb4 = Call POST '/api/push/comet' $null 'application/x-www-form-urlencoded' @{ device_name='CAM-A'; port='9528'; user_name='admin'; pass_wd=$secretHeartbeat; serialno='SN-A001'; channel_num='0' }
Check ($hb4.Status -eq 200 -and $hb4.Text -eq '{}') 'comet with empty queue returns {}' $hb4.Text
$gateHeader = Enqueue 'header comet gate' '/api/commands/gate/open' @{ deviceName='CAM-A'; channelNum=1; delay=610 }
# Invoke-WebRequest -Form sends multipart; test multipart and X-Comet header explicitly.
$hb5 = Invoke-WebRequest -Uri "$Base/api/push/heartbeat" -Method Post -Form @{ device_name='CAM-A'; ipaddr='192.168.1.50'; port='9528'; user_name='admin'; pass_wd=$secretHeartbeat; serialno='SN-A001'; channel_num='0' } -Headers @{ 'X-Comet'='true' } -UseBasicParsing
$j5 = $hb5.Content | ConvertFrom-Json
Check ($hb5.StatusCode -eq 200 -and $j5.Response_AlarmInfoPlate.delay -eq 610) 'multipart heartbeat with X-Comet=true returns nested command' $hb5.Content

# ---------- remaining push types ----------
$r = Call POST '/api/push/gio-in' '{"AlarmGioIn":{"DeviceName":"CAM-A","Ipaddr":"192.168.1.50","serialno":"SN-A001","Result":{"TriggerResult":{"Source":1,"Value":1}}}}'
Check ($r.Status -eq 200 -and $r.Json.code -eq 0) 'gio-in accepted' $r.Text
$r = Call POST '/api/push/serial-data' '{"SerialData":{"DeviceName":"CAM-A","Ipaddr":"192.168.1.50","serialno":"SN-A001","channel":"0","serialChannel":1,"data":"AQIDBA==","dataLen":4}}'
Check ($r.Status -eq 200 -and $r.Json.code -eq 0) 'serial-data accepted' $r.Text
$r = Call POST '/api/push/trigger-image' '{"Ipaddr":"192.168.1.50","TriggerImage":{"ImageFile":"VHJpZ2dlckltYWdlU2VudGluZWxBQUFBQQ==","ImageFileLen":4}}'
Check ($r.Status -eq 200 -and $r.Json.code -eq 0) 'trigger-image accepted' $r.Text
$r = Call POST '/api/push/barrier-gate' '{"DeviceName":"CAM-A","Ipaddr":"192.168.1.50","serialno":"SN-A001","Channel":"0","Cmd":"gate_status","Result":{"connect_status":1,"enable":1,"gate_ctrl_id":0,"gate_status":1}}'
Check ($r.Status -eq 200 -and $r.Json.code -eq 0) 'barrier-gate accepted' $r.Text
$r = Call POST '/api/push/whitelist-reply' '{"white_list_replay_operate":{"msg_id":10001,"status":200}}'
Check ($r.Status -eq 200 -and $r.Json.code -eq 0) 'whitelist-reply accepted (snake_case msg_id)' $r.Text
$r = Call POST '/api/push/ad-reply' '{"code":0,"msg":"ok","result":{"type":"get_ad_config","body":{"ad_type":2}}}'
Check ($r.Status -eq 200 -and $r.Json.code -eq 0) 'ad-reply accepted' $r.Text
$r = Call POST '/api/push/plate' '{}'
Check ($r.Status -eq 400 -and $r.Json.code -eq 400) 'empty AlarmInfoPlate -> 400 JSON' $r.Text
$r = Call POST '/api/push/gio-in' '{"AlarmGioIn":{}}'
Check ($r.Status -eq 200 -and $r.Json.code -eq 0) 'gio-in tolerates absent optional TriggerResult' $r.Text

# ---------- stored events, callbacks, devices, redaction ----------
$devices = (GetData '/api/devices').data
Check (@($devices).Count -ge 1 -and (@($devices) | ForEach-Object { $_.deviceName }) -contains 'CAM-A') 'devices aggregated' ($devices | ConvertTo-Json -Depth 5 -Compress)
$callbackPage = (GetData '/api/callbacks').data
$callbacks = @($callbackPage.items)
Check ($callbacks.Count -eq 2) 'two callbacks buffered' ($callbacks | ConvertTo-Json -Depth 6 -Compress)
$wlcb = $callbacks | Where-Object { $_.endpoint -eq 'whitelist-reply' } | Select-Object -First 1
$adcb = $callbacks | Where-Object { $_.endpoint -eq 'ad-reply' } | Select-Object -First 1
Check ($null -ne $wlcb -and $wlcb.msgId -eq 10001 -and $wlcb.status -eq 200) 'whitelist callback parsed msg_id/status' ($wlcb | ConvertTo-Json -Depth 6 -Compress)
Check ($null -ne $adcb -and $adcb.code -eq 0 -and $adcb.message -eq 'ok') 'ad callback parsed code/msg' ($adcb | ConvertTo-Json -Depth 6 -Compress)
$ev = Call GET '/api/events?limit=1000'
$events = @($ev.Json.data.items)
$types = $events | ForEach-Object { $_.type } | Sort-Object -Unique
Check ($events.Count -ge 11) 'events stored' "count=$($events.Count) types=$($types -join ',')"
Check ($ev.Text -notmatch [regex]::Escape($imgBig) -and $ev.Text -notmatch [regex]::Escape($imgSmall) -and $ev.Text -notmatch [regex]::Escape($imgBin)) 'events redact image base64 at every depth' 'image sentinel leaked'
Check ($ev.Text -notmatch 'VHJpZ2dlckltYWdlU2VudGluZWxBQUFBQQ') 'events redact trigger image base64' 'trigger image sentinel leaked'
Check ($ev.Text -notmatch 'Pa55-Comet-Secret-9871' -and $ev.Text -notmatch 'pass_wd') 'events exclude heartbeat password' 'password leaked'
$firstPlate = $events | Where-Object { $_.type -eq 'plate' -and $_.plateId -eq 'PLT-20261221-0001' } | Select-Object -First 1
Check ($null -ne $firstPlate -and $firstPlate.payload.AlarmInfoPlate.Result.PlateResult.imagefile -eq $null -and $firstPlate.payload.AlarmInfoPlate.Plates[0].binimagefile -eq $null -and $firstPlate.payload.AlarmInfoPlate.Result.PlateResult.license -eq '粤B12345') 'plate event keeps metadata, drops image keys' ($firstPlate | ConvertTo-Json -Depth 12 -Compress)
$detail = Call GET "/api/events/$($firstPlate.id)"
Check ($detail.Status -eq 200 -and $detail.Json.data.id -eq $firstPlate.id) 'event by id'
$hbEvents = @($events | Where-Object { $_.type -eq 'heartbeat' })
Check ($hbEvents.Count -ge 5) 'heartbeat/comet events recorded' "count=$($hbEvents.Count)"

# ---------- raw JSON logging: structure/values kept, binary/credentials masked ----------
$rawSecret = 'RawJsonSecret-9472'
$r = Call POST '/api/push/barrier-gate' ('{"DeviceName":"CAM-A","password":"' + $rawSecret + '","Result":{"gate_status":1}}')
Check ($r.Status -eq 200) 'barrier-gate JSON with password accepted for log redaction check' $r.Text

# ---------- logs: file output, API filters, secrets ----------
Start-Sleep -Milliseconds 400
$files = @(Get-ChildItem -Path $script:LogDir -Filter '*.log' -File -ErrorAction SilentlyContinue)
Check ($files.Count -ge 1) 'Serilog rolling file written' "dir=$($script:LogDir)"
$allLog = ($files | ForEach-Object { Get-Content $_.FullName -Raw -Encoding UTF8 }) -join "`n"
Check ($allLog -match '收到车牌识别推送' -and $allLog -match 'PLT-20261221-0001') 'log file contains plate info line' ''
Check ($allLog -match 'HTTP POST /api/push/plate' -and $allLog -match '200') 'log file contains request logging' ''
Check ($allLog -notmatch 'Pa55-Comet-Secret-9871' -and $allLog -notmatch [regex]::Escape($imgBig) -and $allLog -notmatch 'broker-secret' -and $allLog -notmatch 'oss-secret-key') 'log file contains no password/image/secret' 'secret sentinel leaked'
Check ($allLog -notmatch [regex]::Escape($rawSecret)) 'raw JSON log masks password fields' 'raw JSON password leaked'
Check ($allLog -match '设备原始 JSON path=/api/push/plate.*TEST-CAM-01.*"timeStamp":"2026-12-21 09:30:00"') 'raw JSON log keeps the original timeStamp string' ''
$rawPlateLine = $allLog -split "`r?`n" | Where-Object { $_ -match '设备原始 JSON path=/api/push/plate' -and $_ -match 'PLT-20261221-0001' } | Select-Object -First 1
$rawPlate = $null
if ($rawPlateLine -and $rawPlateLine -match ' body=(\{.*\})$') { try { $rawPlate = $Matches[1] | ConvertFrom-Json } catch {} }
Check ($null -ne $rawPlate -and $rawPlate.AlarmInfoPlate.deviceName -eq 'CAM-A' -and $rawPlate.AlarmInfoPlate.channel -eq 0 -and $rawPlate.AlarmInfoPlate.ipaddr -eq '192.168.1.50' -and $rawPlate.AlarmInfoPlate.Result.PlateResult.license -eq '粤B12345' -and $rawPlate.AlarmInfoPlate.Result.PlateResult.plateid -eq 'PLT-20261221-0001' -and $rawPlate.AlarmInfoPlate.Result.PlateResult.Confidence -eq 95.5 -and $rawPlate.AlarmInfoPlate.Plates.Count -eq 1) 'raw JSON log keeps full plate structure and parameters' $rawPlateLine
Check ($null -ne $rawPlate -and $rawPlate.AlarmInfoPlate.Result.PlateResult.imagefile -match '^<base64 omitted: \d+ chars>$' -and $rawPlate.AlarmInfoPlate.Result.PlateResult.imagefragmentfile -match '^<base64 omitted: \d+ chars>$' -and $rawPlate.AlarmInfoPlate.Result.PlateResult.binimagefile -match '^<base64 omitted: \d+ chars>$' -and $rawPlate.AlarmInfoPlate.Plates[0].binimagefile -match '^<base64 omitted: \d+ chars>$') 'raw JSON log keeps image keys with length placeholders' $rawPlateLine
Check ($allLog -match '设备原始 JSON path=/api/push/gio-in' -and $allLog -match '"Source":1,"Value":1' -and $allLog -match '设备原始 JSON path=/api/push/serial-data' -and $allLog -match '"serialChannel":1,"data":"AQIDBA==","dataLen":4') 'raw JSON log covers other device push types and exact parameters' ''
Check ($allLog -match '设备原始 JSON path=/api/push/barrier-gate' -and $allLog -match '"password":"\*\*\*"') 'raw JSON log keeps password key with masked value' ''
$rawLogs = Call GET '/api/logs?contains=%E8%AE%BE%E5%A4%87%E5%8E%9F%E5%A7%8B%20JSON&limit=1000'
Check ($rawLogs.Status -eq 200 -and @($rawLogs.Json.data.lines | Where-Object { $_ -match '设备原始 JSON path=/api/push/plate' -and $_ -match 'PLT-20261221-0001' }).Count -ge 1) 'raw JSON lines searchable through logs API' $rawLogs.Text.Substring(0, [Math]::Min(300, $rawLogs.Text.Length))
$logs = Call GET '/api/logs?limit=1000'
Check ($logs.Status -eq 200 -and $logs.Json.code -eq 0 -and @($logs.Json.data.lines).Count -gt 0) 'logs API returns entries' "status=$($logs.Status)"
$logsText = $logs.Text
Check ($logsText -notmatch 'Pa55-Comet-Secret-9871' -and $logsText -notmatch 'broker-secret' -and $logsText -notmatch 'oss-secret-key') 'logs API contains no secrets' ''
$logsFiltered = Call GET '/api/logs?contains=%E8%BD%A6%E7%89%8C%E8%AF%86%E5%88%AB&limit=50'
Check ($logsFiltered.Status -eq 200 -and @($logsFiltered.Json.data.lines).Count -gt 0) 'logs API Chinese contains filter' "count=$(@($logsFiltered.Json.data.lines).Count)"
$logsLevel = Call GET '/api/logs?level=Warning&limit=100'
Check ($logsLevel.Status -eq 200 -and @($logsLevel.Json.data.lines | Where-Object { $_ -notmatch '\[WRN\]' }).Count -eq 0) 'logs API level filter' ($logsLevel.Text.Substring(0, [Math]::Min(300, $logsLevel.Text.Length)))
$tail = Call GET '/api/logs/tail?lines=5'
Check ($tail.Status -eq 200 -and @($tail.Json.data.lines).Count -eq 5 -and $tail.Json.data.lines[0] -le $tail.Json.data.lines[4]) 'logs tail lines=5 in chronological order' "count=$(@($tail.Json.data.lines).Count)"
$badTail = Call GET '/api/logs/tail?lines=0'
Check ($badTail.Status -eq 200 -and @($badTail.Json.data.lines).Count -eq 1) 'logs tail lines clamped to 1' $badTail.Text
$r = Call GET '/api/logs?limit=0'
Check ($r.Status -eq 200 -and ($r.Json.data.lines.Count -le 1)) 'logs limit clamped to 1' $r.Text

# ---------- deletion and status ----------
$r = Call DELETE '/api/callbacks'
Check ($r.Status -eq 200 -and (Call GET '/api/callbacks').Json.data.items.Count -eq 0) 'callbacks cleared'
$r = Call DELETE '/api/events'
Check ($r.Status -eq 200 -and (Call GET '/api/events').Json.data.items.Count -eq 0) 'events cleared'
$st = (Call GET '/api/status').Json.data
Check ($st.pendingCommands -eq 0 -and $st.bufferedEvents -eq 0 -and $st.bufferedCallbacks -eq 0) 'status counters updated' ($st | ConvertTo-Json -Compress)
$root = Invoke-WebRequest "$Base/" -MaximumRedirection 0 -SkipHttpErrorCheck -UseBasicParsing -ErrorAction SilentlyContinue
Check ($root.StatusCode -eq 302 -and $root.Headers.Location -eq '/swagger') 'root redirects to /swagger' "status=$($root.StatusCode) loc=$($root.Headers.Location)"
$sw = Call GET '/api/does-not-exist'
Check ($sw.Status -eq 404) 'unknown API route 404' $sw.Text

"PASS=$($script:Pass) FAIL=$($script:Fail.Count)"
if ($script:Fail.Count -gt 0) { $script:Fail | ForEach-Object { " - $_" }; exit 1 }
