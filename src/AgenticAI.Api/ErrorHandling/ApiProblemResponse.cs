namespace AgenticAI.Api.ErrorHandling;

internal static class ApiProblemResponse
{
    public static Task WriteAsync(
        HttpContext context,
        ApiError error)
    {
        return Results.Problem(
                statusCode: error.StatusCode,
                title: error.Message,
                extensions: new Dictionary<string, object?>
                {
                    ["code"] = error.Code,

                    ["traceId"] =
                        ApiErrorCatalog.GetTraceId(context)
                })
            .ExecuteAsync(context);
    }
}
