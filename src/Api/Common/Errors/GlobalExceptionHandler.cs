using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using DomainErrors = CqrsApiExample.Domain.Common.DomainErrors.Errors;

namespace CqrsApiExample.Api.Common.Errors;

/// <summary>
///     Última linha de defesa para as exceções que ninguém esperava: loga cada uma uma vez,
///     com o stack trace, e responde com um corpo ProblemDetails que não vaza
///     detalhes internos fora de Development.
/// </summary>
public sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    IHostEnvironment environment,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    // Fora do padrão, mas muito usado para "o cliente foi embora antes de respondermos".
    public const int StatusClientClosedRequest = 499;

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            logger.LogInformation("A requisição {Method} {Path} foi cancelada pelo cliente",
                                  httpContext.Request.Method,
                                  httpContext.Request.Path);
            httpContext.Response.StatusCode = StatusClientClosedRequest;
            return true;
        }

        logger.LogError(exception,
                        "Exceção não tratada ao processar {Method} {Path}",
                        httpContext.Request.Method,
                        httpContext.Request.Path);

        var error = DomainErrors.Generic.Ops;
        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = error.Description,
                Type = error.Code,
                Detail = environment.IsDevelopment() ? exception.Message : null,
                Extensions = { ["errorCodes"] = new[] { error.Code } }
            }
        });
    }
}
