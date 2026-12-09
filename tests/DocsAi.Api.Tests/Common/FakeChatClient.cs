using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Amazon.BedrockRuntime.Model;
using Amazon.Runtime;
using Microsoft.Extensions.AI;

namespace DocsAi.Api.Tests.Common;

/// <summary>
/// Stands in for Claude on Bedrock so tests never call AWS. Echoes the last user message
/// and keeps the messages it received so tests can check what the API sent.
/// A user message that starts with one of the trigger words below makes it fail the way Bedrock would,
/// so each test picks its own behaviour without changing shared state.
/// </summary>
public sealed class FakeChatClient : IChatClient
{
    public const string Throttle = "[throttle]";
    public const string Timeout = "[timeout]";
    public const string NoAccess = "[no-access]";
    public const string Refuse = "[refuse]";
    public const string CutOff = "[cut-off]";

    public const string Garbled = "[garbled]";
    public const string AskTool = "[ask-tool]";
    public const string NoCredentials = "[no-credentials]";
    public const string NoNetwork = "[no-network]";
    public const string Slow = "[slow]";
    public const string CrashMidway = "[crash-midway]";
    public const string SlowTool = "[slow-tool]";
    public const string PlainText = "[plain-text]";

    public IReadOnlyList<ChatMessage> LastMessages { get; private set; } = [];

    public ChatOptions? LastOptions { get; private set; }

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        LastMessages = messages.ToList();
        LastOptions = options;
        var userText = LastMessages.Last(m => m.Role == ChatRole.User).Text;

        return userText switch
        {
            _ when userText.StartsWith(Throttle) => throw new ThrottlingException("Too many requests"),
            _ when userText.StartsWith(Timeout) => throw new ModelTimeoutException("Model timed out"),
            _ when userText.StartsWith(NoAccess) => throw new AccessDeniedException("No access to model"),
            _ when userText.StartsWith(NoCredentials) => throw new AmazonClientException("Unable to get IAM security credentials"),
            _ when userText.StartsWith(NoNetwork) => throw new HttpRequestException("Name or service not known"),
            _ when userText.StartsWith(Slow) => WaitForeverAsync(cancellationToken),
            // With a JSON response format the real Bedrock adapter throws instead of returning a finish reason.
            _ when IsJson(options) && userText.StartsWith(Refuse) => throw NoStructuredOutput("content_filtered"),
            _ when IsJson(options) && userText.StartsWith(CutOff) => throw NoStructuredOutput("max_tokens"),
            _ when IsJson(options) && userText.StartsWith(PlainText) => throw NoStructuredOutput("end_turn"),
            _ when userText.StartsWith(Refuse) => Reply("", ChatFinishReason.ContentFilter),
            _ when userText.StartsWith(CutOff) => Reply("La glucosa es", ChatFinishReason.Length),
            _ when userText.StartsWith(Garbled) => Reply("no es JSON", ChatFinishReason.Stop),
            _ when options?.ResponseFormat is ChatResponseFormatJson => Reply(JsonAnswer(userText), ChatFinishReason.Stop),
            _ => Reply($"echo: {userText}", ChatFinishReason.Stop),
        };
    }

    // When the API asks for JSON, answer like the model would: echo the question and
    // set seeDoctor when the question mentions pain ("dolor").
    private static string JsonAnswer(string userText) => JsonSerializer.Serialize(
        new { answer = $"echo: {userText}", seeDoctor = userText.Contains("dolor", StringComparison.OrdinalIgnoreCase) });

    private static bool IsJson(ChatOptions? options) => options?.ResponseFormat is ChatResponseFormatJson;

    // Same message shape as AWSSDK.Extensions.Bedrock.MEAI when the model skips the structured-output tool.
    private static InvalidOperationException NoStructuredOutput(string stopReason) => new(
        $"Model 'fake' did not return structured output as requested. This may indicate the model refused " +
        $"to follow the tool use instruction, the schema was too complex, or the prompt conflicted with the requirement. StopReason: {stopReason}");

    // Never answers: only the API's deadline (or the caller) can end it.
    private static async Task<ChatResponse> WaitForeverAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(System.Threading.Timeout.InfiniteTimeSpan, cancellationToken);
        throw new UnreachableException();
    }

    private static Task<ChatResponse> Reply(string text, ChatFinishReason finishReason) =>
        Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, text)) { FinishReason = finishReason });

    /// <summary>
    /// Streams the echo word by word. A message that starts with <see cref="AskTool"/> makes it call
    /// the lab reference tool for "glucosa" first, like Claude would, and then answer with the tool's result.
    /// </summary>
    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        LastMessages = messages.ToList();
        LastOptions = options;
        var userText = LastMessages.Last(m => m.Role == ChatRole.User).Text;
        await Task.Yield();

        if (userText.StartsWith(Throttle))
        {
            throw new ThrottlingException("Too many requests");
        }

        if (userText.StartsWith(Slow))
        {
            yield return new ChatResponseUpdate(ChatRole.Assistant, "La glucosa ");
            await Task.Delay(System.Threading.Timeout.InfiniteTimeSpan, cancellationToken);
        }

        if (userText.StartsWith(CrashMidway))
        {
            yield return new ChatResponseUpdate(ChatRole.Assistant, "La glucosa ");
            yield return new ChatResponseUpdate(ChatRole.Assistant, "es ");
            throw new InvalidOperationException("Unexpected adapter failure");
        }

        if (userText.StartsWith(Refuse))
        {
            yield return new ChatResponseUpdate(ChatRole.Assistant, "") { FinishReason = ChatFinishReason.ContentFilter };
            yield break;
        }

        var toolResult = LastMessages.SelectMany(m => m.Contents).OfType<FunctionResultContent>().FirstOrDefault();
        var tool = options?.Tools?.OfType<AIFunction>().FirstOrDefault();

        // Each round takes 0.7 s: under a 1 s deadline per round, over a 1 s deadline for the whole call.
        if (userText.StartsWith(SlowTool))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(700), cancellationToken);
        }

        if (toolResult is null && tool is not null && (userText.StartsWith(AskTool) || userText.StartsWith(SlowTool)))
        {
            yield return new ChatResponseUpdate
            {
                Role = ChatRole.Assistant,
                Contents = [new FunctionCallContent("call-1", tool.Name, new Dictionary<string, object?> { ["test"] = "glucosa" })],
                FinishReason = ChatFinishReason.ToolCalls,
            };
            yield break;
        }

        var text = toolResult is null ? $"echo: {userText}" : $"Referencia: {JsonSerializer.Serialize(toolResult.Result)}";
        foreach (var chunk in text.Split(' '))
        {
            yield return new ChatResponseUpdate(ChatRole.Assistant, chunk + " ");
        }

        yield return new ChatResponseUpdate { Role = ChatRole.Assistant, FinishReason = ChatFinishReason.Stop };
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}
