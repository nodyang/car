using System.Web.Http;
using System.Xml.Serialization;
using PlateRecognition.Net481.Models;
using test;

namespace PlateRecognition.Net481.Controllers;

[RoutePrefix("api/test")]
public sealed class TestController : ApiController
{
    /// <summary>模拟调用 GateService.PostGateInfo，业务参数与 verifydata 均为测试固定值。</summary>
    [HttpGet]
    [Route("gate-info")]
    public ApiResult<object> TestGateInfo()
    {
        var request = new RoadRequest
        {
            guid = Guid.NewGuid().ToString(),       // 唯一编号
            gatecode = "420101",                    // 卡口代码
            ioflag = "E",                           // 进出方向
            roadcode = "01",                        // 通道代码
            gateweight = 12300,                     // 卡口称重
            emptyflag = "1",                        // 重空车标志
            trucked = "鲁BA998T",                   // 车牌号
            conta1 = "CONA1",                       // 前箱号，可以为空
            conta2 = "CONTA2",                      // 后箱号，可以为空
            eportcardid = "1000000032390"           // 电子口岸卡卡号
        };

        // 签名前数据：RoadRequest 序列化后的 XML 文本，每次随 guid 生成。
        var serializer = new XmlSerializer(typeof(RoadRequest));
        string source;
        using (var writer = new StringWriter())
        {
            serializer.Serialize(writer, request);
            source = writer.ToString();
        }

        // 签名后数据：这里直接写死一个模拟值，仅用于跑通调用。
        // 如果对方真实校验签名，必须换成按对方算法和密钥对 source 签名后的结果。
        string verifydata = "MOCK-VERIFY-DATA";

        var service = new GateService();
        service.Timeout = 30000;
        var response = service.PostGateInfo(request, verifydata);

        return ApiResult<object>.Ok(new
        {
            request,
            source,
            verifydata,
            response
        });
    }
}
