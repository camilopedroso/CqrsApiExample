using System.Diagnostics;
using CqrsApiExample.Api.Common.Http;
using CqrsApiExample.Domain.Common.Results;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Options;

namespace CqrsApiExample.Api.Common.Errors;

public class CqrsApiExampleProblemDetailsFactory(IOptions<ApiBehaviorOptions> options) : ProblemDetailsFactory
{
    private readonly ApiBehaviorOptions _options =
        options?.Value ?? throw new ArgumentNullException(nameof(options));

    public override ProblemDetails CreateProblemDetails(
        HttpContext httpContext,
        int? statusCode = null,
        string? title = null,
        string? type = null,
        string? detail = null,
        string? instance = null)
    {
        statusCode ??= 500;

        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Type = type,
            Detail = detail,
            Instance = instance,
        };

        ApplyProblemDetailsDefaults(httpContext, problemDetails, statusCode.Value);

        return problemDetails;
    }

    public override ValidationProblemDetails CreateValidationProblemDetails(
        HttpContext httpContext,
        ModelStateDictionary modelStateDictionary,
        int? statusCode = null,
        string? title = null,
        string? type = null,
        string? detail = null,
        string? instance = null)
    {
        ArgumentNullException.ThrowIfNull(modelStateDictionary);

        statusCode ??= 400;

        // Montado aqui, e não pelo construtor que recebe o ModelState, porque esse construtor põe
        // "The input was not valid." no lugar de um erro sem mensagem.
        Dictionary<string, string[]> errors = ToErrorMessages(modelStateDictionary);

        var problemDetails = new ValidationProblemDetails(errors)
        {
            Status = statusCode,
            // Sem título informado, o de validação em português, em vez do padrão em inglês.
            Title = title ?? FrameworkMessages.ValidationTitle,
            Type = type,
            Detail = detail,
            Instance = instance,
        };

        ApplyProblemDetailsDefaults(httpContext, problemDetails, statusCode.Value);

        return problemDetails;
    }

    /// <summary>
    ///     As mensagens de cada campo com erro, agrupadas pelo nome do campo, como faz o construtor
    ///     de <see cref="ValidationProblemDetails"/>. Um erro sem mensagem (uma exceção do leitor de
    ///     JSON, por exemplo) recebe <see cref="FrameworkMessages.InvalidInput"/>.
    /// </summary>
    private static Dictionary<string, string[]> ToErrorMessages(ModelStateDictionary modelStateDictionary)
    {
        Dictionary<string, string[]> errors = new(StringComparer.Ordinal);

        foreach (KeyValuePair<string, ModelStateEntry> entry in modelStateDictionary)
        {
            ModelErrorCollection entryErrors = entry.Value.Errors;

            if (entryErrors.Count == 0)
            {
                continue;
            }

            string[] messages = [.. entryErrors.Select(ToMessage)];
            errors.Add(entry.Key, messages);
        }

        return errors;

        static string ToMessage(ModelError error) =>
            string.IsNullOrEmpty(error.ErrorMessage) ? FrameworkMessages.InvalidInput : error.ErrorMessage;
    }

    private void ApplyProblemDetailsDefaults(
        HttpContext httpContext,
        ProblemDetails problemDetails,
        int statusCode)
    {
        problemDetails.Status ??= statusCode;

        // Um problema sem título (por exemplo, um 415 do próprio MVC) recebe o título em português do status.
        problemDetails.Title ??= FrameworkMessages.TitleFor(statusCode);

        if (_options.ClientErrorMapping.TryGetValue(statusCode, out var clientErrorData))
        {
            problemDetails.Title ??= clientErrorData.Title;
            problemDetails.Type ??= clientErrorData.Link;
        }

        var traceId = Activity.Current?.Id ?? httpContext?.TraceIdentifier;
        if (traceId != null)
        {
            problemDetails.Extensions["traceId"] = traceId;
        }

        // Os erros devolvidos pela aplicação, ou um erro de requisição para os problemas que o
        // framework levantou sozinho (por exemplo, 415), para toda resposta de problema ter errorCodes.
        var errors = httpContext?.Items[HttpContextItemKeys.Errors] as IReadOnlyList<Error>;
        if (errors is null && RequestErrors.ForStatusCode(statusCode) is { } requestError)
        {
            errors = [requestError];
        }

        if (errors is not null)
        {
            problemDetails.Extensions["errorCodes"] = errors.Select(e => e.Code).Distinct();
        }
    }
}
