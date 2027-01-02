using AgenticAI.Api.Application.Chat.Exceptions;

using Microsoft.AspNetCore.Diagnostics;

namespace AgenticAI.Api.ErrorHandling;

public sealed class LlmExceptionHandler<TException>
    : IExceptionHandler
    where TException : LlmException
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is not TException)
        {
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();

        var error = ApiErrorCatalog.Resolve(exception);

        await ApiProblemResponse.WriteAsync(
            httpContext,
            error);

        return true;
    }
}
