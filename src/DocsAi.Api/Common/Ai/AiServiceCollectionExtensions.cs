using Amazon.BedrockRuntime;
using Amazon.Runtime;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace DocsAi.Api.Common.Ai;

public static class AiServiceCollectionExtensions
{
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

        services.AddChatClient(sp =>
            {
                var options = sp.GetRequiredService<IOptions<BedrockOptions>>().Value;
                return sp.GetRequiredService<IAmazonBedrockRuntime>().AsIChatClient(options.ModelId);
            })
            .ConfigureOptions(options =>
                options.MaxOutputTokens ??= bedrock.MaxOutputTokens);

        services.AddExceptionHandler<AiExceptionHandler>();

        return services;
    }
}
