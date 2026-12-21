namespace PlateRecognition.Api.Services;

/// <summary>控制器或业务校验抛出的可预期错误，由全局异常处理转为 JSON。</summary>
public sealed class ApiException : Exception
{
    public int StatusCode { get; }
    public int Code { get; }
    public Dictionary<string, string[]>? Errors { get; }

    public ApiException(string message, int statusCode = StatusCodes.Status400BadRequest, int code = 400, Dictionary<string, string[]>? errors = null)
        : base(message)
    {
        StatusCode = statusCode;
        Code = code;
        Errors = errors;
    }
}
