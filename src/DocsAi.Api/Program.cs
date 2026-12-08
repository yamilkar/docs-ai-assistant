using DocsAi.Api.Common.Ai;
using DocsAi.Api.Features.Chat;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddClaudeOnBedrock(builder.Configuration);
builder.Services.AddScoped<ChatService>();
builder.Services.AddSingleton<LabReferenceTool>();

var app = builder.Build();

app.UseExceptionHandler();

app.MapGet("/health", () => Results.Ok(new HealthResponse("healthy")))
    .WithName("Health");

app.MapControllers();

app.Run();

public record HealthResponse(string Status);
