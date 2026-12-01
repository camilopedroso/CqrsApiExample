using CqrsApiExample.Api.Common.Mapping;
using CqrsApiExample.Api.Common.Security;
using CqrsApiExample.Application.Auth;
using CqrsApiExample.Application.Auth.Commands.Login;
using CqrsApiExample.Application.Common.Messaging;
using CqrsApiExample.Contracts.Auth;
using CqrsApiExample.Domain.Common.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CqrsApiExample.Api.Controllers;

/// <summary>
///     Endpoints de autenticação (<c>/api/auth</c>). Anônimos: é por eles que um cliente obtém um token.
/// </summary>
/// <remarks>
///     Todos os outros endpoints exigem token (a política de autorização fallback em
///     <c>AddPresentation</c>), então este controller abre mão explicitamente com
///     <see cref="AllowAnonymousAttribute"/>. Um teste de arquitetura confere que toda action
///     diz se é anônima ou protegida.
/// </remarks>
[Route("api/[controller]")]
[AllowAnonymous]
// Limite rígido por IP: toda tentativa roda o hasher de senhas, que é lento, e é em rajadas que senhas são adivinhadas.
[EnableRateLimiting(RateLimitingPolicies.Authentication)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public class AuthController : ApiControllerBase
{
    /// <summary>
    ///     POST /api/auth/login: troca um email e uma senha por um token de acesso.
    ///     401 Auth.InvalidCredentials para um email desconhecido ou uma senha errada (a mesma resposta
    ///     para os dois), 400 quando falta um campo.
    /// </summary>
    [HttpPost("login")]
    [ProducesResponseType<AccessTokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> Login(
        LoginRequest request,
        [FromServices] IRequestHandler<LoginCommand, Result<AccessTokenDto>> handler,
        CancellationToken cancellationToken)
    {
        LoginCommand command = new(request.Email, request.Password);

        Result<AccessTokenDto> result = await handler.Handle(command, cancellationToken);

        return result.Match(ToOkResponse, errors => Problem(errors));

        IActionResult ToOkResponse(AccessTokenDto accessToken)
        {
            AccessTokenResponse response = accessToken.ToResponse();

            // Um token é uma credencial: nenhum navegador ou proxy pode guardar uma cópia (RFC 6749, 5.1).
            HttpContext?.Response.Headers.CacheControl = "no-store";

            return Ok(response);
        }
    }
}
