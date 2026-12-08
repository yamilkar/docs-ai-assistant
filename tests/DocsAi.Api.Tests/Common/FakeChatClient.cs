using Amazon.BedrockRuntime.Model;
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

    public IReadOnlyList<ChatMessage> LastMessages { get; private set; } = [];

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        LastMessages = messages.ToList();
        var userText = LastMessages.Last(m => m.Role == ChatRole.User).Text;

        return userText switch
        {
            _ when userText.StartsWith(Throttle) => throw new ThrottlingException("Too many requests"),
            _ when userText.StartsWith(Timeout) => throw new ModelTimeoutException("Model timed out"),
            _ when userText.StartsWith(NoAccess) => throw new AccessDeniedException("No access to model"),
            _ when userText.StartsWith(Refuse) => Reply("", ChatFinishReason.ContentFilter),
            _ when userText.StartsWith(CutOff) => Reply("La glucosa es", ChatFinishReason.Length),
            _ => Reply($"echo: {userText}", ChatFinishReason.Stop),
        };
    }

    private static Task<ChatResponse> Reply(string text, ChatFinishReason finishReason) =>
        Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, text)) { FinishReason = finishReason });

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}
