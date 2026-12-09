using Microsoft.Extensions.AI;

namespace DocsAi.Api.Common.Ai;

/// <summary>
/// On Bedrock, structured output is a forced tool call. When the model doesn't make that call
/// (it refused, ran out of tokens or answered in plain text), the AWS adapter throws a plain
/// <see cref="InvalidOperationException"/> instead of returning a finish reason. This turns it into
/// <see cref="ModelResponseException"/>, so the caller gets model_refused or model_incomplete, not a 500.
/// The adapter has no typed exception for this, so the check relies on its message text.
/// </summary>
public sealed class StructuredOutputGuardChatClient(IChatClient innerClient) : DelegatingChatClient(innerClient)
{
    internal const string AdapterMessage = "did not return structured output";

    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.GetResponseAsync(messages, options, cancellationToken);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains(AdapterMessage, StringComparison.Ordinal))
        {
            throw new ModelResponseException(FinishReasonFrom(ex.Message));
        }
    }

    // The adapter ends its message with "StopReason: <bedrock stop reason>".
    private static ChatFinishReason? FinishReasonFrom(string message) =>
        message.Contains("content_filtered", StringComparison.Ordinal) || message.Contains("guardrail_intervened", StringComparison.Ordinal)
            ? ChatFinishReason.ContentFilter
            : message.Contains("max_tokens", StringComparison.Ordinal)
                ? ChatFinishReason.Length
                : null;
}
