using System.ComponentModel.DataAnnotations;

namespace DocsAi.Api.Common.Ai;

/// <summary>
/// Which Claude model to call on Amazon Bedrock and how long to wait for it. Bound from the "Bedrock" config section.
/// </summary>
public sealed class BedrockOptions
{
    public const string SectionName = "Bedrock";

    /// <summary>An inference profile id, such as <c>global.anthropic.claude-opus-5-5</c>.</summary>
    [Required]
    public string ModelId { get; init; } = "";

    /// <summary>How long one HTTP attempt to Bedrock may take before it is abandoned (retries get their own).</summary>
    [Range(1, 300)]
    public int TimeoutSeconds { get; init; } = 30;

    /// <summary>Deadline for a whole model call, retries and tool rounds included, streaming or not.</summary>
    [Range(1, 600)]
    public int RequestTimeoutSeconds { get; init; } = 45;

    /// <summary>How many times the AWS SDK retries throttling and transient errors.</summary>
    [Range(0, 5)]
    public int MaxRetries { get; init; } = 2;

    /// <summary>Upper bound for the length of one model reply.</summary>
    [Range(1, 16000)]
    public int MaxOutputTokens { get; init; } = 1024;
}
