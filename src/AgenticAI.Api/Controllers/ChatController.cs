using AgenticAI.Api.Application.Chat;
using AgenticAI.Api.Contracts.Chat;

using Microsoft.AspNetCore.Mvc;

namespace AgenticAI.Api.Controllers;

[ApiController]
[Route("api/chat")]
public sealed class ChatController : ControllerBase
{
    private readonly IChatService _chatService;

    public ChatController(IChatService chatService)
    {
        _chatService = chatService;
    }

    [HttpPost]
    [ProducesResponseType(
        typeof(ChatResponseDto),
        StatusCodes.Status200OK)]
    [ProducesResponseType(
        typeof(ValidationProblemDetails),
        StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ChatResponseDto>> Post(
        [FromBody] ChatRequestDto request,
        CancellationToken cancellationToken)
    {
        var response = await _chatService.GetResponseAsync(
            request.Message,
            cancellationToken);

        return Ok(new ChatResponseDto
        {
            Response = response
        });
    }
}
