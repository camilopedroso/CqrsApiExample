using CqrsApiExample.Api.Common.Http;
using CqrsApiExample.Domain.Common.Results;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CqrsApiExample.Api.Controllers;

/// <summary>
///     Base dos controllers da API: transforma os <see cref="Error"/>s devolvidos pela
///     camada Application em respostas ProblemDetails.
/// </summary>
[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary>
    ///     Erros de validação viram um 400 <see cref="ValidationProblemDetails"/>
    ///     agrupado por campo; nos outros casos, o primeiro erro decide o status code.
    /// </summary>
    protected IActionResult Problem(IReadOnlyList<Error> errors)
    {
        if (errors.Count is 0)
        {
            return Problem();
        }

        // Lido pelo CqrsApiExampleProblemDetailsFactory para adicionar "errorCodes" a toda resposta de problema.
        HttpContext?.Items[HttpContextItemKeys.Errors] = errors;

        return errors.All(error => error.Type == ErrorType.Validation)
            ? ValidationProblem(errors)
            : (IActionResult)Problem(errors[0]);
    }

    private ObjectResult Problem(Error error)
    {
        var statusCode = error.Type switch
        {
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            _ => StatusCodes.Status500InternalServerError,
        };

        return Problem(statusCode: statusCode, title: error.Description, type: error.Code);
    }

    private ActionResult ValidationProblem(IReadOnlyList<Error> errors)
    {
        var modelStateDictionary = new ModelStateDictionary();

        foreach (var error in errors)
        {
            // O ValidationProblemDetails agrupa as mensagens pelo campo de entrada.
            modelStateDictionary.AddModelError(
                error.Field ?? error.Code,
                error.Description);
        }

        return ValidationProblem(modelStateDictionary);
    }
}
