using Microsoft.Extensions.AI;

namespace DocsAi.Api.Common.Ai;

/// <summary>
/// The model answered, but the answer can't be used: it declined (a safety stop) or it was cut off.
/// </summary>
public sealed class ModelResponseException(ChatFinishReason? finishReason)
    : Exception($"The model stopped with finish reason '{finishReason}'.")
{
    public ChatFinishReason? FinishReason { get; } = finishReason;
}

public static class ChatResponseExtensions
{
    /// <summary>
    /// Returns the reply text, or throws when the model declined or ran out of tokens,
    /// so a refusal or a half sentence never reaches the patient as a normal 200 answer.
    /// </summary>
    public static string GetCompleteText(this ChatResponse response)
    {
        if (response.FinishReason == ChatFinishReason.ContentFilter ||
            response.FinishReason == ChatFinishReason.Length ||
            string.IsNullOrWhiteSpace(response.Text))
        {
            throw new ModelResponseException(response.FinishReason);
        }

        return response.Text;
    }
}
