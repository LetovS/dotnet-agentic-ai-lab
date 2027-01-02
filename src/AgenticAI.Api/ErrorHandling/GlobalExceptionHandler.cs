using Microsoft.AspNetCore.Diagnostics;

namespace AgenticAI.Api.ErrorHandling;

public sealed class GlobalExceptionHandler
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await ApiProblemResponse.WriteAsync(
            httpContext,
            ApiErrorCatalog.InternalError);

        return true;
    }
}
