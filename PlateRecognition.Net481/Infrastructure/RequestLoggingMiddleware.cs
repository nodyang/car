using System.Diagnostics;
using Microsoft.Owin;
using Serilog;

namespace PlateRecognition.Net481.Infrastructure;

/// <summary>OWIN 请求摘要：方法、路径、状态码与耗时，不记录查询字符串与请求体。</summary>
public sealed class RequestLoggingMiddleware
{
    private static readonly Serilog.ILogger Logger = Log.ForContext<RequestLoggingMiddleware>();
    private readonly Func<IDictionary<string, object>, Task> _next;

    public RequestLoggingMiddleware(Func<IDictionary<string, object>, Task> next)
    {
        _next = next;
    }

    public async Task Invoke(IDictionary<string, object> environment)
    {
        var context = new OwinContext(environment);
        var stopwatch = Stopwatch.StartNew();
        try
        {
            await _next(environment);
        }
        finally
        {
            stopwatch.Stop();
            var status = context.Response.StatusCode;
            if (status >= 500)
                Logger.Error("HTTP {RequestMethod} {RequestPath} -> {StatusCode} in {Elapsed:0.0000} ms", context.Request.Method, context.Request.Path, status, stopwatch.Elapsed.TotalMilliseconds);
            else
                Logger.Information("HTTP {RequestMethod} {RequestPath} -> {StatusCode} in {Elapsed:0.0000} ms", context.Request.Method, context.Request.Path, status, stopwatch.Elapsed.TotalMilliseconds);
        }
    }
}
