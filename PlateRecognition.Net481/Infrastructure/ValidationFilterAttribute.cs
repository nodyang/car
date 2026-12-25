using System.Net;
using System.Net.Http;
using System.Web.Http.Controllers;
using System.Web.Http.Filters;
using PlateRecognition.Net481.Models;
using Serilog;

namespace PlateRecognition.Net481.Infrastructure;

/// <summary>将 DataAnnotations / JSON 反序列化错误统一为 ApiError 结构。</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class ValidationFilterAttribute : ActionFilterAttribute
{
    private static readonly Serilog.ILogger Logger = Log.ForContext<ValidationFilterAttribute>();

    public override void OnActionExecuting(HttpActionContext actionContext)
    {
        foreach (var parameter in actionContext.ActionDescriptor.GetParameters())
        {
            var type = parameter.ParameterType;
            if (type.IsValueType || type == typeof(string) || parameter.IsOptional) continue;
            if (!actionContext.ActionArguments.TryGetValue(parameter.ParameterName, out var argument) || argument is null)
                actionContext.ModelState.AddModelError("body", "请求体不能为空。");
        }

        if (actionContext.ModelState.IsValid) return;
        var errors = actionContext.ModelState
            .Where(pair => pair.Value.Errors.Count > 0)
            .ToDictionary(
                pair => string.IsNullOrEmpty(pair.Key) ? "body" : ToFieldPath(pair.Key),
                pair => pair.Value.Errors
                    .Select(error => string.IsNullOrWhiteSpace(error.ErrorMessage)
                        ? (string.IsNullOrWhiteSpace(error.Exception?.Message) ? "无效值" : error.Exception.Message)
                        : error.ErrorMessage)
                    .ToArray());
        var traceId = Guid.NewGuid().ToString("N");
        var error = new ApiError
        {
            Code = 400,
            Message = "请求参数校验失败。",
            Errors = errors,
            TraceId = traceId
        };
        Logger.Warning("请求参数校验失败 path={Path} traceId={TraceId} errors={Errors}",
            actionContext.Request.RequestUri.AbsolutePath, traceId, string.Join(" | ", errors.Select(pair => pair.Key + ": " + string.Join(",", pair.Value))));
        actionContext.Response = actionContext.Request.CreateResponse(HttpStatusCode.BadRequest, error);
    }

    private static string ToFieldPath(string key)
    {
        // Json.NET 对属性错误使用 "request.Prop" 或 "request[0].Prop"；去掉参数名前的冗余。
        var dot = key.IndexOf('.');
        return dot > 0 && key.IndexOf('[') != 0 ? key.Substring(dot + 1) : key;
    }
}
