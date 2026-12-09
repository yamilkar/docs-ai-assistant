# docs-ai-assistant

AI-powered document Q&A API built with ASP.NET Core: RAG over your documents (pgvector), LLM tool calling, an MCP server for AI agents, Docker, AWS and GitHub Actions CI/CD.

## Run it

Requires the .NET 10 SDK.

```bash
dotnet test
dotnet run --project src/DocsAi.Api
curl http://localhost:5283/health
```

## Chat with Claude on Amazon Bedrock

`POST /chat` sends a message to Claude on Amazon Bedrock through `Microsoft.Extensions.AI` (`IChatClient`).
Bedrock uses AWS credentials, not an API key, so nothing secret lives in the repo:

1. In the AWS console, enable access to the Claude model in Amazon Bedrock (region `us-east-1`).
2. Sign in locally with a profile: `aws configure sso --profile docs-ai`, then `aws sso login --profile docs-ai`.
3. Tell the API which profile to use (stored outside the repo with user secrets):

```bash
dotnet user-secrets set "AWS:Profile" "docs-ai" --project src/DocsAi.Api
dotnet run --project src/DocsAi.Api
curl -X POST http://localhost:5283/chat -H "Content-Type: application/json" -d '{"message":"¿Qué mide la hemoglobina glicosilada?"}'
```

The model id is `Bedrock:ModelId` in `appsettings.json`. It is an inference profile id: `global.anthropic.claude-opus-5-5` routes globally; use the `us.` prefix instead to keep traffic in the US (about 10% more). The bare `anthropic.claude-opus-5-5` returns a 400 in most regions.
Decision: this project uses `global.` on purpose (lower cost, better availability), accepting that Bedrock may process requests in any AWS region. A deployment that must keep health data in one geography should switch to a regional profile such as `us.`.
`Bedrock:TimeoutSeconds` (per HTTP attempt, default 30), `Bedrock:MaxRetries` (2), `Bedrock:RequestTimeoutSeconds` (deadline for the whole model call, retries and streaming included, 45) and `Bedrock:MaxOutputTokens` (1024) tune the client.

### Endpoints

- `POST /chat` returns typed JSON: `{ "reply": "...", "seeDoctor": false }`. The model answers in a JSON schema built from a C# record (structured output).
- `POST /chat/stream` streams the reply as Server-Sent Events (`delta`, then `done` or `error`), so the voice app can start speaking early. Here the model can call the `get_reference_range` tool, which returns general reference ranges for common lab tests.

```bash
curl -N -X POST http://localhost:5283/chat/stream -H "Content-Type: application/json" -d '{"message":"Mi glucosa en ayunas salió 110, ¿es normal?"}'
```

### Errors

Model failures come back as `ProblemDetails` with a `code` the app can act on, never with AWS error text or a stack trace:

| Situation | Status | `code` |
| --- | --- | --- |
| Bedrock throttling or quota | 429 | `model_busy` |
| Model or HTTP timeout | 504 | `model_timeout` |
| Other Bedrock errors (no model access, bad model id, missing credentials, no network...) | 503 | `model_unavailable` |
| The model declined to answer | 422 | `model_refused` |
| The reply was cut off, empty or not valid JSON | 502 | `model_incomplete` |

On `/chat/stream` the status is already 200 when the model fails, so the same `code` arrives in an `error` event.
In production (ECS on Fargate) the task role provides the credentials.

## Working with AI agents

This repo is built with AI coding agents (Claude Code). `CLAUDE.md` holds the rules the agent follows.
Notes on what the agent did well and what I corrected:

- _Day 1:_
- _Day 2:_ added `/chat` with Microsoft.Extensions.AI and Claude on Bedrock. The plan said "API key in user secrets", but Bedrock authenticates with AWS credentials, so only the profile name goes in user secrets. Tests swap the real `IChatClient` for a fake one, so they never call AWS.
- _Day 3:_ structured output, tool calling, streaming and error handling. Findings: on Bedrock a JSON response format can't be combined with tools in the same call (the MEAI adapter implements the format with Bedrock's tool mechanism), so `/chat` uses structured output and `/chat/stream` uses tools. Retries stay in the AWS SDK (standard retry mode) instead of adding a second retry layer. Only the Bedrock client is faked in tests, so the real pipeline (options, function invocation loop) runs in every test.
