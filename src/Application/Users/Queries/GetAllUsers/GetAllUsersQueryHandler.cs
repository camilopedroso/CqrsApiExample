using CqrsApiExample.Application.Common.Interfaces.Persistence;
using CqrsApiExample.Application.Common.Messaging;
using CqrsApiExample.Application.Common.Paging;
using CqrsApiExample.Domain.Common.Results;

namespace CqrsApiExample.Application.Users.Queries.GetAllUsers;

/// <summary>Devolve uma página de usuários como <see cref="UserDto" />s, dos mais antigos para os mais novos.</summary>
/// <remarks>
///     <para>
///         Um query handler: depende só de <see cref="IUserQueries" />, nunca do repositório
///         nem da unit of work (um teste de arquitetura garante isso). O lado de leitura projeta direto
///         para <see cref="UserDto" />, então nenhum agregado <c>User</c> é montado e nada é rastreado.
///     </para>
///     <para>
///         Quem chama o recebe envolvido em <c>LoggingDecorator</c> → <c>AuthorizationDecorator</c> →
///         <c>ValidationDecorator</c>, então quem chama é um administrador e os valores de paginação estão
///         dentro dos limites quando <see cref="Handle" /> roda. O controller converte a página num
///         <c>PagedResponse&lt;UserResponse&gt;</c> e responde 200.
///     </para>
/// </remarks>
public sealed class GetAllUsersQueryHandler(IUserQueries userQueries) :
    IRequestHandler<GetAllUsersQuery, Result<PagedResult<UserDto>>>
{
    public async Task<Result<PagedResult<UserDto>>> Handle(
        GetAllUsersQuery request,
        CancellationToken cancellationToken)
    {
        // A ordenação (por CreatedAt), o skip e a contagem são feitos pelo banco,
        // nas duas implementações de IUserQueries.
        PagedResult<UserDto> page = await userQueries.GetPageAsync(request.Page, request.PageSize, cancellationToken);

        // Uma página vazia (nenhum usuário, ou depois da última página) é um sucesso, não um erro.
        return page;
    }
}
