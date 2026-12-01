using CqrsApiExample.Domain.Common.Results;

namespace CqrsApiExample.Api.Common.Errors;

/// <summary>
///     Erros sobre a própria requisição HTTP, levantados antes de qualquer código
///     da aplicação rodar (corpo ilegível, token ausente ou inválido, rota desconhecida,
///     método ou tipo de conteúdo errado, requisições demais).
/// </summary>
public static class RequestErrors
{
    public static Error Invalid =>
        Error.Validation(code: "Request.Invalid", description: "Não foi possível ler a requisição.");

    public static Error NotFound =>
        Error.NotFound(code: "Request.NotFound", description: "Nenhum endpoint corresponde ao caminho da requisição.");

    // Levantado pelo middleware de autenticação: sem token, ou com um token expirado, mal assinado
    // ou de outro issuer/audience. O header WWW-Authenticate diz qual.
    public static Error Unauthorized =>
        Error.Unauthorized(code: "Request.Unauthorized", description: "É preciso um token de acesso válido.");

    public static Error Forbidden =>
        Error.Forbidden(code: "Request.Forbidden", description: "O token de acesso não permite esta requisição.");

    public static Error MethodNotAllowed =>
        Error.Failure(code: "Request.MethodNotAllowed", description: "Este endpoint não aceita este método HTTP.");

    public static Error UnsupportedMediaType =>
        Error.Failure(code: "Request.UnsupportedMediaType", description: "O tipo de conteúdo da requisição não é suportado.");

    // Levantado pelo rate limiter; o header Retry-After diz quando tentar de novo.
    public static Error TooManyRequests =>
        Error.Failure(code: "Request.TooManyRequests", description: "Requisições demais. Tente de novo mais tarde.");

    /// <summary>
    ///     O código de uma resposta de problema que o framework produziu sem um erro
    ///     da aplicação, a partir do status code.
    /// </summary>
    public static Error? ForStatusCode(int statusCode) => statusCode switch
    {
        StatusCodes.Status401Unauthorized => Unauthorized,
        StatusCodes.Status403Forbidden => Forbidden,
        StatusCodes.Status404NotFound => NotFound,
        StatusCodes.Status405MethodNotAllowed => MethodNotAllowed,
        StatusCodes.Status415UnsupportedMediaType => UnsupportedMediaType,
        StatusCodes.Status429TooManyRequests => TooManyRequests,
        _ => null
    };
}
