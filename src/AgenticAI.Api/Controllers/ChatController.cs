using System.Text;
using System.Text.Json;

using AgenticAI.Api.Application.Chat;
using AgenticAI.Api.Contracts.Chat;

using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;

namespace AgenticAI.Api.Controllers;

[ApiController]
[Route("api/chat")]
public sealed class ChatController : ControllerBase
{
    private readonly IChatService _chatService;
    private const string SSE_CONTENT_TYPE = "text/event-stream";

    public ChatController(IChatService chatService)
    {
        _chatService = chatService;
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
        await foreach (var text in stream
            .WithCancellation(cancellationToken))
        {
            await WriteSseEventAsync(
                "delta",
                new { text },
                cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();

        await WriteSseEventAsync(
            "completed",
            new { },
            cancellationToken);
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
