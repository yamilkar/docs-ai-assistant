using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DocsAi.Api.Features.Chat;
using DocsAi.Api.Tests.Common;
using Microsoft.Extensions.AI;

namespace DocsAi.Api.Tests.Features.Chat;

[Collection(ApiCollection.Name)]
public class ChatStreamTests(ApiFixture api)
{
    private readonly HttpClient _client = api.Client;

    [Fact]
    public async Task Post_ChatStream_SendsReplyInPiecesThenDone()
    {
        var (response, events) = await StreamAsync("¿Qué es la glucosa?");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        var deltas = events.Where(e => e.Type == "delta").ToList();
        Assert.True(deltas.Count > 1, "the reply should arrive in more than one piece");
        Assert.Equal("echo: ¿Qué es la glucosa?", string.Concat(deltas.Select(e => e.Data.Text)).Trim());
        Assert.Equal("done", events[^1].Type);
    }

    [Fact]
    public async Task Post_ChatStream_OffersTheLabReferenceTool()
    {
        await StreamAsync("Hola");

        var tool = Assert.Single(api.ChatClient.LastOptions?.Tools ?? []);
        Assert.Equal(LabReferenceTool.Name, tool.Name);
    }

    [Fact]
    public async Task Post_ChatStream_RunsTheToolAndAnswersWithItsResult()
    {
        var (_, events) = await StreamAsync($"{FakeChatClient.AskTool} ¿Mi glucosa de 110 está bien?");

        var reply = string.Concat(events.Where(e => e.Type == "delta").Select(e => e.Data.Text));
        Assert.Contains("70 a 99 mg/dL", reply);
        Assert.Contains(api.ChatClient.LastMessages, m => m.Contents.OfType<FunctionResultContent>().Any());
        Assert.Equal("done", events[^1].Type);
    }

    [Theory]
    [InlineData(FakeChatClient.Throttle, "model_busy")]
    [InlineData(FakeChatClient.Refuse, "model_refused")]
    public async Task Post_ChatStream_WhenModelFails_SendsErrorEvent(string trigger, string code)
    {
        var (response, events) = await StreamAsync($"{trigger} Hola");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var error = Assert.Single(events);
        Assert.Equal("error", error.Type);
        Assert.Equal(code, error.Data.Code);
    }

    [Theory]
    [InlineData(FakeChatClient.CrashMidway, "model_unavailable")]
    [InlineData(FakeChatClient.Slow, "model_timeout")]
    public async Task Post_ChatStream_WhenModelFailsMidway_EndsWithErrorEvent(string trigger, string code)
    {
        var (response, events) = await StreamAsync($"{trigger} Hola");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("delta", events[0].Type);
        Assert.Equal("error", events[^1].Type);
        Assert.Equal(code, events[^1].Data.Code);
    }

    [Fact]
    public async Task Post_ChatStream_DeadlineCoversToolRounds()
    {
        // Two rounds of 0.7 s each: only a deadline for the whole call (1 s in tests) stops it.
        var (_, events) = await StreamAsync($"{FakeChatClient.SlowTool} ¿Mi glucosa está bien?");

        var error = Assert.Single(events);
        Assert.Equal("model_timeout", error.Data.Code);
    }

    [Fact]
    public async Task Post_ChatStream_WithoutMessage_ReturnsBadRequest()
    {
        var response = await _client.PostAsJsonAsync("/chat/stream", new { message = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task<(HttpResponseMessage Response, List<SseEvent> Events)> StreamAsync(string message)
    {
        var response = await _client.PostAsJsonAsync("/chat/stream", new ChatRequest(message));
        var body = await response.Content.ReadAsStringAsync();
        return (response, ParseEvents(body));
    }

    // Minimal Server-Sent Events parser: events are separated by a blank line,
    // each with an "event:" line and a "data:" line holding JSON.
    private static List<SseEvent> ParseEvents(string body) =>
        body.Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            .Select(block => block.Split('\n'))
            .Select(lines => new SseEvent(
                lines.Single(l => l.StartsWith("event: "))["event: ".Length..],
                JsonSerializer.Deserialize<ChatStreamEvent>(
                    lines.Single(l => l.StartsWith("data: "))["data: ".Length..], JsonSerializerOptions.Web)!))
            .ToList();

    private sealed record SseEvent(string Type, ChatStreamEvent Data);
}
