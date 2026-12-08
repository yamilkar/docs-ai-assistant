using DocsAi.Api.Common.Ai;
using Microsoft.Extensions.AI;

namespace DocsAi.Api.Features.Chat;

public sealed class ChatService(IChatClient chatClient)
{
    internal const string SystemPrompt =
        "Eres el asistente de Mi Salud. Respondes en español, con frases cortas y claras. " +
        "Explicas conceptos médicos generales, pero nunca das diagnósticos ni cambias tratamientos: " +
        "para eso, recomienda hablar con el médico.";

    public async Task<ChatReply> SendAsync(string message, CancellationToken cancellationToken)
    {
        List<ChatMessage> messages =
        [
            new(ChatRole.System, SystemPrompt),
            new(ChatRole.User, message),
        ];

        // GetResponseAsync<T> sends ChatAnswer's JSON schema as the response format
        // and parses the model's JSON back into a C# record.
        var response = await chatClient.GetResponseAsync<ChatAnswer>(messages, cancellationToken: cancellationToken);
        response.GetCompleteText();

        if (!response.TryGetResult(out var answer) || string.IsNullOrWhiteSpace(answer.Answer))
        {
            throw new ModelResponseException(response.FinishReason);
        }

        return new ChatReply(answer.Answer, answer.SeeDoctor);
    }
}
