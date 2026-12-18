using CqrsApiExample.Api.Common.Mapping;
using CqrsApiExample.Api.Common.Security;
using CqrsApiExample.Application.Common.Messaging;
using CqrsApiExample.Application.Common.Paging;
using CqrsApiExample.Application.Users;
using CqrsApiExample.Application.Users.Commands.ChangeUserName;
using CqrsApiExample.Application.Users.Commands.CreateUser;
using CqrsApiExample.Application.Users.Queries.GetAllUsers;
using CqrsApiExample.Application.Users.Queries.GetUserById;
using CqrsApiExample.Contracts.Common;
using CqrsApiExample.Contracts.User;
using CqrsApiExample.Domain.Common.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CqrsApiExample.Api.Controllers;

/// <summary>
///     Os endpoints de usuários (<c>/api/users</c>). Cada action recebe o único handler de que
///     precisa ([FromServices]), então suas dependências ficam explícitas, em vez de escondidas atrás de um mediator.
/// </summary>
/// <remarks>
///     Toda action segue os mesmos passos: monta uma query ou um comando a partir da rota ou do
///     contrato da requisição, chama o handler e faz o <c>Match</c> do resultado: o sucesso vira um
///     contrato de resposta (pelos mapeamentos <c>ToResponse</c>), os erros viram um ProblemDetails
///     (<see cref="ApiControllerBase.Problem(IReadOnlyList{Error})"/>).
///     O controller nunca vê entidades de domínio: os handlers devolvem read models (<see cref="UserDto"/>).
///     O handler que ele recebe vem envolvido por LoggingDecorator → AuthorizationDecorator → ValidationDecorator (veja
///     <c>Application/DependencyInjection.cs</c>), então a entrada já está validada quando o
///     handler roda. Exceções inesperadas não são capturadas aqui: o GlobalExceptionHandler as responde.
///     <para>
///         <b>Por que [FromServices] na action, e não no construtor.</b> O [FromServices] diz ao model
///         binding para pegar aquele parâmetro do container de DI (o escopo da requisição), e não da
///         rota, da query string ou do corpo. Cada action pede só o próprio handler, então:
///         <list type="bullet">
///             <item>
///                 uma requisição monta só a cadeia de handlers que usa. Com injeção no construtor, toda
///                 requisição montaria os três handlers e suas dependências (repositórios, unit
///                 of work, DbContext), até os que a action nunca chama;
///             </item>
///             <item>
///                 a assinatura da action mostra exatamente qual caso de uso ela executa, o que um mediator
///                 escondia atrás de um <c>Send(request)</c> genérico;
///             </item>
///             <item>
///                 os testes unitários chamam a action com um handler mockado como um argumento comum, sem
///                 container e sem construtor para preencher.
///             </item>
///         </list>
///         Desde o ASP.NET Core 7, o [ApiController] infere [FromServices] para um parâmetro cujo tipo
///         está registrado na DI, então o atributo poderia ser omitido. Ele fica de propósito: deixa a
///         origem do binding óbvia e não depende de uma convenção que o leitor pode não conhecer.
///     </para>
/// </remarks>
[Route("api/[controller]")]
// Ler usuários exige token; o cadastro não (o CreateUser abre mão com [AllowAnonymous]).
// A política fallback exigiria de qualquer jeito: o atributo diz isso onde o leitor olha.
[Authorize]
// Qualquer action pode falhar de forma inesperada; o GlobalExceptionHandler responde com este 500.
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public class UsersController : ApiControllerBase
{
    /// <summary>
    ///     GET /api/users?page=&amp;pageSize=: uma página de usuários, os mais antigos primeiro (20 por página
    ///     por padrão, no máximo 100). Só administradores: 403 Auth.Forbidden para qualquer outro, 401 sem um
    ///     token válido, 400 Paging.* para uma página ou um tamanho de página fora dos limites.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<PagedResponse<UserResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> GetUsers(
        [FromQuery] PageRequest paging,
        // Resolvido pela DI para esta requisição, e não lido da requisição HTTP (veja as observações da classe).
        [FromServices] IRequestHandler<GetAllUsersQuery, Result<PagedResult<UserDto>>> handler,
        CancellationToken cancellationToken)
    {
        GetAllUsersQuery query = new(paging.Page, paging.PageSize);

        Result<PagedResult<UserDto>> result = await handler.Handle(query, cancellationToken);

        return result.Match(ToOkResponse, errors => Problem(errors));

        IActionResult ToOkResponse(PagedResult<UserDto> page)
        {
            PagedResponse<UserResponse> response = page.ToResponse(user => user.ToResponse());

            return Ok(response);
        }
    }

    /// <summary>GET /api/users/{id}: um usuário, ou 404 User.NotFound. Um usuário só pode ler a si mesmo (senão, 403 Auth.Forbidden); um administrador pode ler qualquer um.</summary>
    /// <remarks>
    ///     A restrição de rota <c>guid</c> responde a um id que não é GUID com 404 Request.NotFound
    ///     antes de esta action rodar; <see cref="Guid.Empty"/> recebe 400 User.InvalidId do validator.
    /// </remarks>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> GetUser(
        Guid id,
        [FromServices] IRequestHandler<GetUserByIdQuery, Result<UserDto>> handler,
        CancellationToken cancellationToken)
    {
        GetUserByIdQuery query = new(id);

        Result<UserDto> result = await handler.Handle(query, cancellationToken);

        return result.Match(ToOkResponse, errors => Problem(errors));

        IActionResult ToOkResponse(UserDto user)
        {
            UserResponse response = user.ToResponse();

            return Ok(response);
        }
    }

    /// <summary>
    ///     POST /api/users: cadastra um usuário. 201 com um header Location apontando para o GetUser,
    ///     400 para entrada inválida, 409 User.DuplicateEmail quando o email já está em uso.
    ///     Anônimo: é assim que um usuário novo ganha uma conta para fazer login.
    /// </summary>
    [HttpPost]
    [AllowAnonymous]
    // O mesmo limite rígido por IP do login: o cadastro também gera o hash de uma senha.
    [EnableRateLimiting(RateLimitingPolicies.Authentication)]
    [ProducesResponseType<UserResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> CreateUser(
        CreateUserRequest request,
        [FromServices] IRequestHandler<CreateUserCommand, Result<UserDto>> handler,
        CancellationToken cancellationToken)
    {
        // O contrato (projeto Contracts) é mapeado para o comando (Application), para a
        // API pública e o caso de uso poderem mudar de forma independente.
        CreateUserCommand command = new(request.Name, request.Surname, request.Email, request.Password);

        Result<UserDto> result = await handler.Handle(command, cancellationToken);

        return result.Match(ToCreatedResponse, errors => Problem(errors));

        IActionResult ToCreatedResponse(UserDto createdUser)
        {
            // Location: /api/users/{id}, montado a partir da rota do GetUser. É um tipo anônimo, então precisa de var.
            var routeValues = new { id = createdUser.Id };
            UserResponse response = createdUser.ToResponse();

            return CreatedAtAction(nameof(GetUser), routeValues, response);
        }
    }

    /// <summary>
    ///     PUT /api/users/{id}/name: troca o nome e o sobrenome. 200 com o
    ///     usuário atualizado, 400 para entrada inválida, 404 User.NotFound.
    ///     Um usuário só pode mudar o próprio nome (senão, 403
    ///     Auth.Forbidden); um administrador pode mudar o de qualquer um.
    /// </summary>
    /// <remarks>
    ///     PUT porque o recurso <c>name</c> é substituído inteiro (nome e
    ///     sobrenome juntos), e repetir a mesma requisição dá o mesmo
    ///     resultado.
    /// </remarks>
    [HttpPut("{id:guid}/name")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> ChangeUserName(
        Guid id,
        ChangeUserNameRequest request,
        [FromServices] IRequestHandler<ChangeUserNameCommand, Result<UserDto>> handler,
        CancellationToken cancellationToken)
    {
        // O id vem da rota; o nome e o sobrenome, do corpo.
        ChangeUserNameCommand command = new(id, request.Name, request.Surname);

        Result<UserDto> result = await handler.Handle(command, cancellationToken);

        return result.Match(ToOkResponse, errors => Problem(errors));

        IActionResult ToOkResponse(UserDto user)
        {
            UserResponse response = user.ToResponse();

            return Ok(response);
        }
    }
}
