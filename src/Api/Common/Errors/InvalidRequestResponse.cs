using CqrsApiExample.Api.Common.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace CqrsApiExample.Api.Common.Errors;

/// <summary>
///     Resposta para as requisições que o MVC não consegue ler (por exemplo, JSON malformado).
///     A validação de negócio acontece no pipeline da aplicação; isto só cobre a entrada
///     que nunca chega lá, com o mesmo formato e um código de erro.
/// </summary>
public static class InvalidRequestResponse
{
    public static IActionResult Create(ActionContext context)
    {
        context.HttpContext.Items[HttpContextItemKeys.Errors] = new[] { RequestErrors.Invalid };

        ProblemDetailsFactory problemDetailsFactory =
            context.HttpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>();

        ValidationProblemDetails problemDetails =
            problemDetailsFactory.CreateValidationProblemDetails(context.HttpContext,
                                                                 context.ModelState);

        return new BadRequestObjectResult(problemDetails)
        {
            ContentTypes = { "application/problem+json" }
        };
    }
}
