using System.Net.ServerSentEvents;
using System.Text.Json.Serialization;

namespace DocsAi.Api.Features.Chat;

/// <summary>
/// One Server-Sent Event of POST /chat/stream. The event type tells the client what the data holds:
/// "delta" (a piece of the reply), "done" (the reply is complete) or "error" (the reply failed midway).
/// </summary>
public sealed record ChatStreamEvent(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Text = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Code = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Detail = null)
{
    public static SseItem<ChatStreamEvent> Delta(string text) => new(new(Text: text), "delta");

    public static SseItem<ChatStreamEvent> Done() => new(new(), "done");

    public static SseItem<ChatStreamEvent> Error(string code, string? detail) => new(new(Code: code, Detail: detail), "error");
}
