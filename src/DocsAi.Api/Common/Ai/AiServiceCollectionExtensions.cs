using Amazon.BedrockRuntime;
using Amazon.Runtime;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace DocsAi.Api.Common.Ai;

public static class AiServiceCollectionExtensions
{
    public const string BedrockClientKey = "bedrock";

    /// <summary>
    /// Registers an <see cref="IChatClient"/> backed by Claude on Amazon Bedrock.
    /// AWS credentials come from the default chain (local profile, env vars or the ECS task role), never from config files.
    /// </summary>
    public static IServiceCollection AddClaudeOnBedrock(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<BedrockOptions>()
            .Bind(configuration.GetSection(BedrockOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Timeout and retries live in the AWS SDK: it already retries throttling and 5xx errors
        // with exponential backoff, so the API doesn't add a second retry layer on top.
        var bedrock = configuration.GetSection(BedrockOptions.SectionName).Get<BedrockOptions>() ?? new BedrockOptions();
        var awsOptions = configuration.GetAWSOptions();
        awsOptions.DefaultClientConfig.Timeout = TimeSpan.FromSeconds(bedrock.TimeoutSeconds);
        awsOptions.DefaultClientConfig.MaxErrorRetry = bedrock.MaxRetries;
        awsOptions.DefaultClientConfig.RetryMode = RequestRetryMode.Standard;

        services.AddDefaultAWSOptions(awsOptions);
        services.AddAWSService<IAmazonBedrockRuntime>();

        // The Bedrock client is registered on its own (keyed) so tests can swap just this piece
        // and still run the rest of the pipeline below.
        services.AddKeyedSingleton<IChatClient>(BedrockClientKey, (sp, _) =>
        {
            var options = sp.GetRequiredService<IOptions<BedrockOptions>>().Value;
            return sp.GetRequiredService<IAmazonBedrockRuntime>().AsIChatClient(options.ModelId);
        });

        services.AddChatClient(sp => sp.GetRequiredKeyedService<IChatClient>(BedrockClientKey))
            .ConfigureOptions(options => options.MaxOutputTokens ??= bedrock.MaxOutputTokens)
            // One deadline for the whole call, tool rounds included, so a slow or throttled model
            // can't hold the patient for minutes. It sits outside function invocation for that reason.
            .Use(inner => new DeadlineChatClient(inner, TimeSpan.FromSeconds(bedrock.RequestTimeoutSeconds)))
            // When the model asks for a tool, run the C# function and send the result back to the model,
            // in a loop, until it answers with text. Capped so a confused model can't loop forever.
            .UseFunctionInvocation(configure: invoker => invoker.MaximumIterationsPerRequest = 3)
            // Innermost, next to Bedrock: translates the adapter's structured-output failure.
            .Use(inner => new StructuredOutputGuardChatClient(inner));

        services.AddExceptionHandler<AiExceptionHandler>();

        return services;
    }
}
