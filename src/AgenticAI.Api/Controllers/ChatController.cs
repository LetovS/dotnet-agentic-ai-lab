using System.Text;
using System.Text.Json;

using AgenticAI.Api.Application.Chat;
using AgenticAI.Api.Contracts.Chat;
using AgenticAI.Api.ErrorHandling;

using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;

namespace AgenticAI.Api.Controllers;

[ApiController]
[Route("api/chat")]
[ProducesResponseType<ProblemDetails>(
    StatusCodes.Status500InternalServerError,
    "application/problem+json")]
[ProducesResponseType<ProblemDetails>(
    StatusCodes.Status502BadGateway,
    "application/problem+json")]
[ProducesResponseType<ProblemDetails>(
    StatusCodes.Status503ServiceUnavailable,
    "application/problem+json")]
[ProducesResponseType<ProblemDetails>(
    StatusCodes.Status504GatewayTimeout,
    "application/problem+json")]
public sealed class ChatController : ControllerBase
{
    private readonly IChatService _chatService;
    private const string SSE_CONTENT_TYPE = "text/event-stream";
    private readonly ILogger<ChatController> _logger;

    public ChatController(IChatService chatService, ILogger<ChatController> logger)
    {
        _chatService = chatService;
        _logger = logger;
    }

    [HttpPost]
    [ProducesResponseType(typeof(ChatResponseDto),StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails),StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ChatResponseDto>> Post(
        [FromBody] ChatRequestDto request,
        CancellationToken cancellationToken)
    {
        var options = MapOptions(request.Options);

        var response = await _chatService.GetResponseAsync(
            request.Message,
            options,
            cancellationToken);

        return Ok(new ChatResponseDto
        {
            Response = response
        });
    }

    [HttpPost("conversation")]
    [ProducesResponseType(typeof(ChatResponseDto),StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails),StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ChatResponseDto>> PostConversation(
        [FromBody] ConversationRequestDto request,
        CancellationToken cancellationToken)
    {
        var messages = request.Messages
            .Select(MapMessage)
            .ToArray();

        var options = MapOptions(request.Options);

        var response = await _chatService.GetConversationResponseAsync(
            messages,
            options,
            cancellationToken);

        return Ok(new ChatResponseDto
        {
            Response = response
        });
    }

    [HttpPost("stream")]
    [ProducesResponseType(typeof(string), StatusCodes.Status200OK, SSE_CONTENT_TYPE)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task PostStream(
        [FromBody] ChatRequestDto request,
        CancellationToken cancellationToken)
    {
        var options = MapOptions(request.Options);

        var stream = _chatService.GetStreamingResponseAsync(
            request.Message,
            options,
            cancellationToken);

        await WriteStreamingResponseAsync(
            stream,
            cancellationToken);
    }

    [HttpPost("conversation/stream")]
    [ProducesResponseType(typeof(string),StatusCodes.Status200OK, SSE_CONTENT_TYPE)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task PostConversationStream(
        [FromBody] ConversationRequestDto request,
        CancellationToken cancellationToken)
    {
        var messages = request.Messages
            .Select(MapMessage)
            .ToArray();

        var options = MapOptions(request.Options);

        var stream = _chatService
            .GetConversationStreamingResponseAsync(
                messages,
                options,
                cancellationToken);

        await WriteStreamingResponseAsync(
            stream,
            cancellationToken);
    }

    private async Task WriteStreamingResponseAsync(
        IAsyncEnumerable<string> stream,
        CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var text in stream
                .WithCancellation(cancellationToken))
            {
                var written = await TryWriteSseEventAsync(
                    "delta",
                    new { text },
                    cancellationToken);

                if (!written)
                {
                    return;
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
        }
        catch (Exception exception)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                if (!Response.HasStarted)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                _logger.LogDebug("Chat stream was cancelled.");

                return;
            }

            if (!Response.HasStarted)
            {
                throw;
            }

            var error = ApiErrorCatalog.Resolve(exception);

            var traceId =
                ApiErrorCatalog.GetTraceId(HttpContext);

            _logger.LogError(
                "Chat stream failed. Code: {Code}, " +
                "ExceptionType: {ExceptionType}, TraceId: {TraceId}.",
                error.Code,
                exception.GetType().Name,
                traceId);

            await TryWriteSseEventAsync(
                "error",
                new
                {
                    code = error.Code,
                    message = error.Message,
                    traceId
                },
                cancellationToken);

            return;
        }

        await TryWriteSseEventAsync(
            "completed",
            new { },
            cancellationToken);
    }

    private async Task<bool> TryWriteSseEventAsync<T>(
        string eventName,
        T payload,
        CancellationToken cancellationToken)
    {
        try
        {
            await WriteSseEventAsync(
                eventName,
                payload,
                cancellationToken);

            return true;
        }
        catch (Exception exception)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                if (!Response.HasStarted)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                _logger.LogDebug(
                    exception,
                    "SSE transmission was cancelled.");

                return false;
            }

            _logger.LogWarning(
                exception,
                "Failed to write SSE event {EventName}.",
                eventName);

            HttpContext.Abort();

            return false;
        }
    }

    private async Task WriteSseEventAsync<T>(
        string eventName,
        T payload,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var json = JsonSerializer.Serialize(payload);

        var frame = $"event: {eventName}\ndata: {json}\n\n";

        var bytes = Encoding.UTF8.GetBytes(frame);

        if (!Response.HasStarted)
        {
            Response.StatusCode = StatusCodes.Status200OK;
            Response.ContentType = $"{SSE_CONTENT_TYPE}; charset=utf-8";

            Response.Headers.CacheControl = "no-cache, no-store";

            HttpContext.Features
                .Get<IHttpResponseBodyFeature>()?
                .DisableBuffering();
        }

        await Response.Body.WriteAsync(
            bytes.AsMemory(),
            cancellationToken);

        await Response.Body.FlushAsync(
            cancellationToken);
    }

    private static ConversationMessage MapMessage(
        ConversationMessageDto message)
    {
        var role = message.Role switch
        {
            ConversationMessageRoles.SYSTEM => ConversationRole.System,
            ConversationMessageRoles.USER => ConversationRole.User,
            ConversationMessageRoles.ASSISTANT => ConversationRole.Assistant,

            _ => throw new ArgumentOutOfRangeException(
                nameof(message),
                message.Role,
                "Unsupported conversation role.")
        };

        return new ConversationMessage(role, message.Content);
    }

    private static GenerationOptions? MapOptions(
        GenerationOptionsDto? options)
    {
        if (options is null)
        {
            return null;
        }

        return new GenerationOptions
        {
            Temperature = options.Temperature,
            TopP = options.TopP,
            TopK = options.TopK,
            MaxOutputTokens = options.MaxOutputTokens,
            Seed = options.Seed
        };
    }
}
