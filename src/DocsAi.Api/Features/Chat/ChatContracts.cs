using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace DocsAi.Api.Features.Chat;

public record ChatRequest([Required, StringLength(4000, MinimumLength = 1)] string Message);

// Named ChatReply, not ChatResponse, to avoid clashing with Microsoft.Extensions.AI.ChatResponse.
/// <param name="Reply">The text the app reads aloud.</param>
/// <param name="SeeDoctor">True when the app should suggest booking a visit with the doctor.</param>
public record ChatReply(string Reply, bool SeeDoctor);

/// <summary>
/// The shape the model must answer in. Microsoft.Extensions.AI turns it into a JSON schema,
/// and the descriptions below become part of that schema, so they are instructions to the model.
/// </summary>
[Description("Respuesta del asistente de Mi Salud a la pregunta del paciente.")]
internal sealed record ChatAnswer(
    [property: Description("La respuesta en español, en frases cortas y claras, lista para leerse en voz alta.")]
    string Answer,
    [property: Description("true si la pregunta describe síntomas, valores fuera de rango o dudas sobre un tratamiento que debe ver un médico.")]
    bool SeeDoctor);
