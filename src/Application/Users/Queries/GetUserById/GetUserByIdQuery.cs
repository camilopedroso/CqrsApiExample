using CqrsApiExample.Application.Common.Authorization;
using CqrsApiExample.Application.Common.Messaging;
using CqrsApiExample.Domain.Common.Results;

namespace CqrsApiExample.Application.Users.Queries.GetUserById;

/// <summary>Busca um usuário pelo id.</summary>
/// <remarks>
///     <para>
///         O <c>UsersController</c> a monta para <c>GET /api/users/{id}</c>. A restrição de rota
///         <c>{id:guid}</c> já recusa tudo o que não é GUID (404 <c>Request.NotFound</c>,
///         vindo do roteamento), então o único valor inválido que sobra é <see cref="Guid.Empty" />, que o
///         <see cref="GetUserByIdQueryValidator" /> responde com 400 <c>User.InvalidId</c>.
///     </para>
///     <para>
///         Uma query, por isso fica em <c>.Queries.</c> e o seu handler lê só pelo
///         <c>IUserQueries</c>. Um id que não existe é uma falha esperada, devolvida como
///         <c>User.NotFound</c> (404), não uma exceção.
///     </para>
///     <para>
///         Um usuário só pode ler a si mesmo; um administrador pode ler qualquer um
///         (<see cref="IOwnerOrAdminRequest" />). Qualquer outro recebe <c>Auth.Forbidden</c> (403), mesmo para
///         um id que não existe, então a resposta nunca confirma quais ids existem. A autorização roda antes
///         da validação, então só um administrador recebe o 400 para <see cref="Guid.Empty" />.
///     </para>
/// </remarks>
/// <param name="Id">O id do usuário.</param>
public sealed record GetUserByIdQuery(Guid Id) : IQuery<Result<UserDto>>, IOwnerOrAdminRequest
{
    // O usuário que está sendo lido é aquele que a regra protege.
    public Guid OwnerId => Id;
}
