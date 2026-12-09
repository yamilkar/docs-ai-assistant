using Amazon.BedrockRuntime;
using Amazon.BedrockRuntime.Model;
using AmazonClientException = Amazon.Runtime.AmazonClientException;
using AmazonServiceException = Amazon.Runtime.AmazonServiceException;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.AI;

namespace DocsAi.Api.Common.Ai;

/// <summary>
/// Turns model and Bedrock failures into ProblemDetails responses the Mi Salud app can act on,
/// without leaking stack traces or AWS error text to the caller.
/// </summary>
public sealed class AiExceptionHandler(IProblemDetailsService problemDetails, ILogger<AiExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var problem = Map(exception, httpContext.RequestAborted);
        if (problem is null)
        {
            return false;
        }

        // Log the type and AWS error code only: the message text can echo the patient's prompt.
        logger.LogWarning("Model call failed: {ExceptionType} {ErrorCode} -> {StatusCode}",
            exception.GetType().Name, (exception as AmazonServiceException)?.ErrorCode, problem.Status);

        httpContext.Response.StatusCode = problem.Status!.Value;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }

    internal static ProblemDetails? Map(Exception exception, CancellationToken requestAborted) => exception switch
    {
        ModelResponseException { FinishReason: var reason } when reason == ChatFinishReason.ContentFilter =>
            Problem(StatusCodes.Status422UnprocessableEntity, "model_refused",
                "El asistente no puede responder esta pregunta. Intenta reformularla o consulta a tu médico."),
        ModelResponseException =>
            Problem(StatusCodes.Status502BadGateway, "model_incomplete",
                "La respuesta del asistente llegó incompleta. Intenta de nuevo."),
        ThrottlingException or ServiceQuotaExceededException =>
            Problem(StatusCodes.Status429TooManyRequests, "model_busy",
                "El asistente está recibiendo muchas consultas. Intenta de nuevo en unos segundos."),
        ModelTimeoutException =>
            Problem(StatusCodes.Status504GatewayTimeout, "model_timeout",
                "El asistente tardó demasiado en responder. Intenta de nuevo."),
        // The AWS SDK reports its own HTTP timeout as a cancellation the caller didn't ask for.
        OperationCanceledException when !requestAborted.IsCancellationRequested =>
            Problem(StatusCodes.Status504GatewayTimeout, "model_timeout",
                "El asistente tardó demasiado en responder. Intenta de nuevo."),
        // Bedrock errors, plus client-side failures such as missing or expired credentials
        // (AmazonClientException) and an unreachable endpoint (HttpRequestException).
        AmazonBedrockRuntimeException or AmazonClientException or HttpRequestException =>
            Unavailable(),
        _ => null,
    };

    /// <summary>The answer for a model failure that has no more specific code.</summary>
    internal static ProblemDetails Unavailable() =>
        Problem(StatusCodes.Status503ServiceUnavailable, "model_unavailable",
            "El asistente no está disponible en este momento.");

    private static ProblemDetails Problem(int status, string code, string detail) => new()
    {
        Status = status,
        Title = code,
        Detail = detail,
        Extensions = { ["code"] = code },
    };
}
