using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace DocsAi.Api.Common.Ai;

/// <summary>
/// Cancels a model call that runs past its deadline. The AWS SDK timeout only bounds one HTTP attempt,
/// and not a stream that stalls after it started; this bounds the whole call.
/// When the deadline hits, the call ends with an <see cref="OperationCanceledException"/>
/// that the caller didn't ask for, which <see cref="AiExceptionHandler"/> reports as model_timeout.
/// </summary>
public sealed class DeadlineChatClient(IChatClient innerClient, TimeSpan deadline) : DelegatingChatClient(innerClient)
{
    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(deadline);
        return await base.GetResponseAsync(messages, options, cts.Token);
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(deadline);
        await foreach (var update in base.GetStreamingResponseAsync(messages, options, cts.Token))
        {
            yield return update;
        }
    }
}
