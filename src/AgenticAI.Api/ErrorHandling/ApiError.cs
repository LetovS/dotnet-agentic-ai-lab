namespace AgenticAI.Api.ErrorHandling;

internal sealed class ApiError
{
    public int StatusCode { get; }

    public string Code { get; }

    public string Message { get; }

    public ApiError(
        int statusCode,
        string code,
        string message)
    {
        StatusCode = statusCode;
        Code = code;
        Message = message;
    }
}
