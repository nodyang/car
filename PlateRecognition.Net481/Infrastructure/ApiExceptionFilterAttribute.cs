using System.Net;
using System.Net.Http;
using System.Web.Http.Filters;
using PlateRecognition.Net481.Models;
using PlateRecognition.Net481.Services;
using Serilog;

namespace PlateRecognition.Net481.Infrastructure;

/// <summary>业务校验异常与其他异常的 JSON 错误封装，带可检索的 traceId。</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class ApiExceptionFilterAttribute : ExceptionFilterAttribute
{
    private static readonly Serilog.ILogger Logger = Log.ForContext<ApiExceptionFilterAttribute>();

    public override void OnException(HttpActionExecutedContext context)
    {
        var traceId = Guid.NewGuid().ToString("N");
        var path = context.Request.RequestUri.AbsolutePath;
        HttpStatusCode status;
        ApiError error;
        if (context.Exception is ApiException api)
        {
            status = (HttpStatusCode)api.StatusCode;
            error = new ApiError
            {
                Code = api.Code,
                Message = api.Message,
                Errors = api.Errors,
                TraceId = traceId
            };
            Logger.Warning("业务校验失败 path={Path} status={Status} traceId={TraceId} message={Message}", path, api.StatusCode, traceId, api.Message);
        }
        else
        {
            status = HttpStatusCode.InternalServerError;
            error = new ApiError
            {
                Code = 500,
                Message = "服务器内部错误，请根据 traceId 检索日志。",
                TraceId = traceId
            };
            Logger.Error(context.Exception, "未处理异常 path={Path} traceId={TraceId}", path, traceId);
        }
        context.Response = context.Request.CreateResponse(status, error);
    }
}
