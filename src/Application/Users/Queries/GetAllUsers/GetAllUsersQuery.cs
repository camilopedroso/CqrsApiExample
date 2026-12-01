using CqrsApiExample.Application.Common.Authorization;
using CqrsApiExample.Application.Common.Messaging;
using CqrsApiExample.Application.Common.Paging;
using CqrsApiExample.Domain.Common.Results;

namespace CqrsApiExample.Application.Users.Queries.GetAllUsers;

/// <summary>Lista os usuários, dos mais antigos para os mais novos, uma página por vez.</summary>
/// <remarks>
///     <para>
///         O <c>UsersController</c> a monta a partir da query string de <c>GET /api/users?page=&amp;pageSize=</c>.
///         O <see cref="GetAllUsersQueryValidator" /> mantém a página em 1 ou mais e o tamanho da página entre
///         1 e <see cref="PagedResult{T}.MaxPageSize" />, então nenhum request consegue puxar a tabela inteira.
///     </para>
///     <para>
///         Uma query, por isso fica em <c>.Queries.</c> e o seu handler lê só pelo <c>IUserQueries</c>.
///         Uma página depois da última é uma página vazia, não um erro.
///     </para>
///     <para>
///         Só para administradores (<see cref="IAdminOnlyRequest" />): a lista contém o email de todos os usuários.
///         Qualquer outro recebe <c>Auth.Forbidden</c> (403) do <c>AuthorizationDecorator</c>.
///     </para>
/// </remarks>
/// <param name="Page">O número da página, a partir de 1.</param>
/// <param name="PageSize">Quantos usuários por página, no máximo <see cref="PagedResult{T}.MaxPageSize" />.</param>
public sealed record GetAllUsersQuery(int Page = PagedResult<UserDto>.FirstPage,
                                      int PageSize = PagedResult<UserDto>.DefaultPageSize)
    : IQuery<Result<PagedResult<UserDto>>>, IAdminOnlyRequest;
