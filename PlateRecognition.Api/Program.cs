using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi;
using PlateRecognition.Api.Models;
using PlateRecognition.Api.Options;
using PlateRecognition.Api.Services;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Protocol 配置同时供 DI 服务与 Serilog 启动配置使用。
var protocolOptions = builder.Configuration.GetSection(ProtocolOptions.SectionName).Get<ProtocolOptions>() ?? new ProtocolOptions();
builder.Services.AddSingleton(protocolOptions);

builder.Host.UseSerilog((context, services, configuration) =>
    configuration.ConfigurePlateLogging(context.HostingEnvironment, services.GetRequiredService<ProtocolOptions>()));

builder.Services
    .AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.DictionaryKeyPolicy = null;
        options.JsonSerializerOptions.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull;
    });

builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var errors = context.ModelState
            .Where(kv => kv.Value is { Errors.Count: > 0 })
            .ToDictionary(
                kv => string.IsNullOrEmpty(kv.Key) ? "body" : kv.Key,
                kv => kv.Value!.Errors
                    .Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? e.Exception?.Message ?? "无效值" : e.ErrorMessage)
                    .ToArray());
        return new BadRequestObjectResult(new ApiError
        {
            Code = StatusCodes.Status400BadRequest,
            Message = "请求参数校验失败。",
            Errors = errors,
            TraceId = context.HttpContext.TraceIdentifier
        });
    };
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "车牌识别一体机 HTTP 推送 API",
        Version = "v1",
        Description = "依据《车牌识别一体机 HTTP 推送协议说明文档 1.9.7》实现：设备推送接收、离线补传确认、命令队列（车牌应答 / comet 轮询）、LCD / 白名单异步回执与日志检索。"
    });
    var xmlPath = Path.Combine(AppContext.BaseDirectory, $"{Assembly.GetExecutingAssembly().GetName().Name}.xml");
    if (File.Exists(xmlPath))
        options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
    options.CustomSchemaIds(type => type.FullName?.Replace("+", ".") ?? type.Name);
    options.SupportNonNullableReferenceTypes();
});

builder.Services.AddSingleton<DeviceCommandQueue>();
builder.Services.AddSingleton<DeviceEventStore>();
builder.Services.AddSingleton<FileLogStore>();

var app = builder.Build();

// 所有请求先记录摘要日志，再进入控制器；不记录请求体，避免口令、base64 图像落盘。
app.UseSerilogRequestLogging(options =>
{
    options.MessageTemplate = "HTTP {RequestMethod} {RequestPath} -> {StatusCode} in {Elapsed:0.0000} ms";
    options.GetLevel = (httpContext, _, exception) =>
        exception is not null || httpContext.Response.StatusCode >= 500
            ? Serilog.Events.LogEventLevel.Error
            : Serilog.Events.LogEventLevel.Information;
});

// 设备 JSON 推送的结构与参数写入控制台和滚动日志文件；默认开启，可用 Protocol:LogRawJson 关闭。
app.UseMiddleware<RawJsonLoggingMiddleware>();

app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (ApiException ex)
    {
        if (context.Response.HasStarted) throw;
        context.Response.StatusCode = ex.StatusCode;
        context.Response.ContentType = "application/json; charset=utf-8";
        var error = new ApiError
        {
            Code = ex.Code,
            Message = ex.Message,
            Errors = ex.Errors,
            TraceId = context.TraceIdentifier
        };
        app.Logger.LogWarning("业务校验失败 path={Path} status={Status} message={Message}", context.Request.Path, ex.StatusCode, ex.Message);
        await context.Response.WriteAsync(ProtocolJson.Serialize(ProtocolJson.ToObject(error)));
    }
    catch (Exception ex)
    {
        if (context.Response.HasStarted) throw;
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/json; charset=utf-8";
        var error = new ApiError
        {
            Code = StatusCodes.Status500InternalServerError,
            Message = "服务器内部错误，请根据 traceId 检索日志。",
            TraceId = context.TraceIdentifier
        };
        app.Logger.LogError(ex, "未处理异常 path={Path} traceId={TraceId}", context.Request.Path, context.TraceIdentifier);
        await context.Response.WriteAsync(ProtocolJson.Serialize(ProtocolJson.ToObject(error)));
    }
});

app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "车牌识别一体机 API v1");
    options.DocumentTitle = "车牌识别一体机 API";
    options.RoutePrefix = "swagger";
});

app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
app.MapControllers();

app.Run();

public partial class Program;
