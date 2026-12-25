using System.Net.Http.Formatting;
using System.Web.Http;
using System.Web.Http.Dependencies;
using Microsoft.Owin;
using Microsoft.Owin.Extensions;
using Newtonsoft.Json.Converters;
using Owin;
using PlateRecognition.Net481.Options;
using PlateRecognition.Net481.Services;
using Swashbuckle.Application;

namespace PlateRecognition.Net481.Infrastructure;

/// <summary>OWIN 自宿主启动：Web API 属性路由、Newtonsoft 序列化、Swagger 与设备原始 JSON 日志。</summary>
public sealed class Startup
{
    private readonly ProtocolOptions _options;
    private readonly string _baseDirectory;

    public Startup(ProtocolOptions options, string baseDirectory)
    {
        _options = options;
        _baseDirectory = baseDirectory;
    }

    public void Configuration(IAppBuilder app)
    {
        var config = new HttpConfiguration();
        config.Formatters.Remove(config.Formatters.XmlFormatter);
        var json = config.Formatters.JsonFormatter.SerializerSettings;
        var settings = ProtocolJson.CreateSettings();
        json.ContractResolver = settings.ContractResolver;
        json.NullValueHandling = settings.NullValueHandling;
        json.DateFormatHandling = settings.DateFormatHandling;
        json.DateParseHandling = settings.DateParseHandling;
        json.Converters.Add(new StringEnumConverter());
        config.Formatters.JsonFormatter.UseDataContractJsonSerializer = false;

        config.MapHttpAttributeRoutes();
        config.Filters.Add(new ApiExceptionFilterAttribute());
        config.Filters.Add(new ValidationFilterAttribute());

        var queue = new DeviceCommandQueue(_options);
        var store = new DeviceEventStore(_options);
        var logs = new FileLogStore(_baseDirectory, _options);
        config.DependencyResolver = new SimpleDependencyResolver(
            _options,
            queue,
            store,
            logs);

        var xmlPath = Path.Combine(_baseDirectory, "PlateRecognition.Net481.xml");
        config.EnableSwagger(c =>
        {
            c.SingleApiVersion("v1", "车牌识别一体机 HTTP 推送 API");
            if (File.Exists(xmlPath)) c.IncludeXmlComments(xmlPath);
            c.DescribeAllEnumsAsStrings();
        }).EnableSwaggerUi(c =>
        {
            c.DocumentTitle("车牌识别一体机 API");
        });

        app.Use<RequestLoggingMiddleware>();
        app.Use<RawJsonLoggingMiddleware>(_options);
        app.Use<SwaggerRedirectMiddleware>();
        app.UseWebApi(config);
        app.UseStageMarker(PipelineStage.MapHandler);
    }
}
