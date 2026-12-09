using DocsAi.Api.Common.Ai;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DocsAi.Api.Tests.Common;

/// <summary>
/// Starts the API once and shares one HttpClient across every test in the "Api" collection.
/// Only the Bedrock client is replaced by <see cref="FakeChatClient"/>; the rest of the chat pipeline is the real one.
/// </summary>
public sealed class ApiFixture : IDisposable
{
    private readonly WebApplicationFactory<Program> _factory;

    public ApiFixture()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            // A short deadline so the timeout tests finish in about a second.
            builder.UseSetting("Bedrock:RequestTimeoutSeconds", "1").ConfigureTestServices(services =>
            {
                services.RemoveAllKeyed<IChatClient>(AiServiceCollectionExtensions.BedrockClientKey);
                services.AddKeyedSingleton<IChatClient>(AiServiceCollectionExtensions.BedrockClientKey, ChatClient);
            }));

        Client = _factory.CreateClient();
    }

    public HttpClient Client { get; }

    public FakeChatClient ChatClient { get; } = new();

    public void Dispose()
    {
        Client.Dispose();
        _factory.Dispose();
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "Api";
}
