using Microsoft.Owin;

namespace PlateRecognition.Net481.Infrastructure;

/// <summary>根路径与 /swagger 的浏览器入口重定向到 Swashbuckle 5 的实际 UI 地址。</summary>
public sealed class SwaggerRedirectMiddleware
{
    private readonly Func<IDictionary<string, object>, Task> _next;

    public SwaggerRedirectMiddleware(Func<IDictionary<string, object>, Task> next)
    {
        _next = next;
    }

    public Task Invoke(IDictionary<string, object> environment)
    {
        var context = new OwinContext(environment);
        if (!string.Equals(context.Request.Method, "GET", StringComparison.OrdinalIgnoreCase))
            return _next(environment);

        var path = (context.Request.Path.Value ?? string.Empty).TrimEnd('/');
        string? location = null;
        if (path.Length == 0) location = "/swagger";
        else if (string.Equals(path, "/swagger", StringComparison.OrdinalIgnoreCase)) location = "/swagger/ui/index";

        if (location is null) return _next(environment);

        context.Response.StatusCode = 302;
        context.Response.Headers["Location"] = location;
        context.Response.ContentLength = 0;
        return Task.CompletedTask;
    }
}
