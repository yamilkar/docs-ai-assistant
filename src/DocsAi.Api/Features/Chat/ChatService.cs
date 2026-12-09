using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using DocsAi.Api.Common.Ai;
using Microsoft.Extensions.AI;

namespace DocsAi.Api.Features.Chat;

public sealed class ChatService(IChatClient chatClient, LabReferenceTool labReferenceTool, ILogger<ChatService> logger)
{
    internal const string SystemPrompt =
        "Eres el asistente de Mi Salud. Respondes en español, con frases cortas y claras. " +
        "Explicas conceptos médicos generales, pero nunca das diagnósticos ni cambias tratamientos: " +
        "para eso, recomienda hablar con el médico.";

    internal const string ToolsPrompt =
        "Cuando hables del rango normal de un análisis, consulta la herramienta get_reference_range " +
        "en vez de dar los números de memoria.";

    public async Task<ChatReply> SendAsync(string message, CancellationToken cancellationToken)
    {
        // GetResponseAsync<T> sends ChatAnswer's JSON schema as the response format
        // and parses the model's JSON back into a C# record.
        // On Bedrock a response format can't be combined with tools, so this call sends no tools.
        var response = await chatClient.GetResponseAsync<ChatAnswer>(
            BuildMessages(SystemPrompt, message), cancellationToken: cancellationToken);
        LogUsage(response.Usage);
        response.GetCompleteText();

        if (!response.TryGetResult(out var answer) || string.IsNullOrWhiteSpace(answer.Answer))
        {
            throw new ModelResponseException(response.FinishReason);
        }

        return new ChatReply(answer.Answer, answer.SeeDoctor);
    }

    /// <summary>
    /// Streams the reply as it is generated, with the lab reference tool available to the model.
    /// Once the first event is sent the HTTP status is already 200, so failures become an "error" event.
    /// </summary>
    public async IAsyncEnumerable<SseItem<ChatStreamEvent>> StreamAsync(
        string message, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var options = new ChatOptions { Tools = [labReferenceTool.AsAIFunction()] };
        var updates = chatClient.GetStreamingResponseAsync(
            BuildMessages($"{SystemPrompt} {ToolsPrompt}", message), options, cancellationToken);

        await using var enumerator = updates.GetAsyncEnumerator(cancellationToken);
        ChatFinishReason? finishReason = null;
        var sentText = false;

        while (true)
        {
            // C# can't yield inside a try/catch, so the catch only records the failure
            // and the error event is sent after it.
            SseItem<ChatStreamEvent>? failure = null;
            try
            {
                if (!await enumerator.MoveNextAsync())
                {
                    break;
                }
            }
            // Every failure except the caller's own cancellation ends the stream with an error event,
            // so the app never gets a dropped connection; unknown failures become model_unavailable.
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                var problem = AiExceptionHandler.Map(ex, cancellationToken) ?? AiExceptionHandler.Unavailable();
                logger.LogWarning("Model stream failed: {ExceptionType} -> {Code}", ex.GetType().Name, problem.Title);
                failure = ChatStreamEvent.Error(problem.Title!, problem.Detail);
            }

            if (failure is { } error)
            {
                yield return error;
                yield break;
            }

            var update = enumerator.Current;
            foreach (var usage in update.Contents.OfType<UsageContent>())
            {
                LogUsage(usage.Details);
            }

            finishReason = update.FinishReason ?? finishReason;
            if (!string.IsNullOrEmpty(update.Text))
            {
                sentText = true;
                yield return ChatStreamEvent.Delta(update.Text);
            }
        }

        if (finishReason == ChatFinishReason.ContentFilter || finishReason == ChatFinishReason.Length || !sentText)
        {
            var problem = AiExceptionHandler.Map(new ModelResponseException(finishReason), cancellationToken)!;
            logger.LogWarning("Model stream ended unusable: finish reason {FinishReason} -> {Code}", finishReason, problem.Title);
            yield return ChatStreamEvent.Error(problem.Title!, problem.Detail);
            yield break;
        }

        yield return ChatStreamEvent.Done();
    }

    // Token counts are what Bedrock bills, so they are logged for every call (never the text itself).
    private void LogUsage(UsageDetails? usage) =>
        logger.LogInformation("Model usage: {InputTokens} input tokens, {OutputTokens} output tokens",
            usage?.InputTokenCount, usage?.OutputTokenCount);

    private static List<ChatMessage> BuildMessages(string systemPrompt, string message) =>
    [
        new(ChatRole.System, systemPrompt),
        new(ChatRole.User, message),
    ];
}
