using Microsoft.AspNetCore.Mvc;

namespace DocsAi.Api.Features.Chat;

[ApiController]
[Route("chat")]
public class ChatController(ChatService chatService) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<ChatReply>> Post(ChatRequest request, CancellationToken cancellationToken)
    {
        var reply = await chatService.SendAsync(request.Message, cancellationToken);
        return Ok(reply);
    }

    /// <summary>
    /// Streams the reply as Server-Sent Events, so the voice app can start speaking before the model finishes.
    /// </summary>
    [HttpPost("stream")]
    [Produces("text/event-stream")]
    public IResult Stream(ChatRequest request, CancellationToken cancellationToken) =>
        TypedResults.ServerSentEvents(chatService.StreamAsync(request.Message, cancellationToken));
}
