using System.Net;
using System.Net.Http.Json;
using DocsAi.Api.Features.Chat;
using DocsAi.Api.Tests.Common;
using Microsoft.AspNetCore.Mvc;

namespace DocsAi.Api.Tests.Features.Chat;

[Collection(ApiCollection.Name)]
public class ChatErrorTests(ApiFixture api)
{
    private readonly HttpClient _client = api.Client;

    [Theory]
    [InlineData(FakeChatClient.Throttle, HttpStatusCode.TooManyRequests, "model_busy")]
    [InlineData(FakeChatClient.Timeout, HttpStatusCode.GatewayTimeout, "model_timeout")]
    [InlineData(FakeChatClient.NoAccess, HttpStatusCode.ServiceUnavailable, "model_unavailable")]
    [InlineData(FakeChatClient.NoCredentials, HttpStatusCode.ServiceUnavailable, "model_unavailable")]
    [InlineData(FakeChatClient.NoNetwork, HttpStatusCode.ServiceUnavailable, "model_unavailable")]
    [InlineData(FakeChatClient.Slow, HttpStatusCode.GatewayTimeout, "model_timeout")]
    [InlineData(FakeChatClient.Refuse, HttpStatusCode.UnprocessableEntity, "model_refused")]
    [InlineData(FakeChatClient.CutOff, HttpStatusCode.BadGateway, "model_incomplete")]
    [InlineData(FakeChatClient.Garbled, HttpStatusCode.BadGateway, "model_incomplete")]
    [InlineData(FakeChatClient.PlainText, HttpStatusCode.BadGateway, "model_incomplete")]
    public async Task Post_Chat_WhenModelFails_ReturnsProblemDetails(string trigger, HttpStatusCode status, string code)
    {
        var response = await _client.PostAsJsonAsync("/chat", new ChatRequest($"{trigger} ¿Qué es la glucosa?"));

        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal(code, problem?.Title);
        Assert.Equal((int)status, problem?.Status);
    }

    [Fact]
    public async Task Post_Chat_WhenModelFails_DoesNotLeakAwsErrorText()
    {
        var response = await _client.PostAsJsonAsync("/chat", new ChatRequest($"{FakeChatClient.NoAccess} Hola"));

        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("No access to model", body);
        Assert.DoesNotContain("   at ", body);
    }
}
