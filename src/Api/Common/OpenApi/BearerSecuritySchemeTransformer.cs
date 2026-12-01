using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CqrsApiExample.Api.Common.OpenApi;

/// <summary>
///     Declara o esquema de token bearer no documento OpenAPI (<c>components.securitySchemes</c>),
///     que é o que dá ao Swagger UI o botão "Authorize".
/// </summary>
/// <remarks>
///     Ele só declara o esquema. Quais operações precisam dele é dito pelo
///     <see cref="BearerSecurityRequirementTransformer"/>, operação por operação.
/// </remarks>
internal sealed class BearerSecuritySchemeTransformer : IOpenApiDocumentTransformer
{
    /// <summary>O nome do esquema no documento; as operações se referem a ele por este nome.</summary>
    public const string SchemeName = "Bearer";

    public Task TransformAsync(OpenApiDocument document,
                               OpenApiDocumentTransformerContext context,
                               CancellationToken cancellationToken)
    {
        OpenApiSecurityScheme bearerScheme = new()
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Token de acesso obtido em POST /api/auth/login."
        };

        document.AddComponent<IOpenApiSecurityScheme>(SchemeName, bearerScheme);

        return Task.CompletedTask;
    }
}
