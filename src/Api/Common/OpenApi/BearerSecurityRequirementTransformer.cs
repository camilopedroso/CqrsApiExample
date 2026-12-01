using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CqrsApiExample.Api.Common.OpenApi;

/// <summary>
///     Marca com o esquema bearer toda operação que precisa de token, para o Swagger UI enviar o
///     token (e mostrar um cadeado) só nessas operações.
/// </summary>
/// <remarks>
///     Espelha a política de autorização fallback: uma operação precisa de token, a menos que seu endpoint
///     tenha <see cref="IAllowAnonymous"/> (<c>[AllowAnonymous]</c> na action ou no controller).
/// </remarks>
internal sealed class BearerSecurityRequirementTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation,
                               OpenApiOperationTransformerContext context,
                               CancellationToken cancellationToken)
    {
        IList<object> endpointMetadata = context.Description.ActionDescriptor.EndpointMetadata;
        bool isAnonymous = endpointMetadata.OfType<IAllowAnonymous>().Any();

        if (isAnonymous)
        {
            return Task.CompletedTask;
        }

        OpenApiSecuritySchemeReference bearerScheme = new(BearerSecuritySchemeTransformer.SchemeName, context.Document);

        // Sem escopos: um token bearer é válido ou não é.
        OpenApiSecurityRequirement requirement = new()
        {
            [bearerScheme] = []
        };

        operation.Security = [requirement];

        return Task.CompletedTask;
    }
}
