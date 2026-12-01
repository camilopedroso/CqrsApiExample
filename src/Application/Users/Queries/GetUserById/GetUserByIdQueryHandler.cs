using CqrsApiExample.Application.Common.Interfaces.Persistence;
using CqrsApiExample.Application.Common.Messaging;
using CqrsApiExample.Domain.Common.DomainErrors;
using CqrsApiExample.Domain.Common.Results;

namespace CqrsApiExample.Application.Users.Queries.GetUserById;

/// <summary>Devolve um usuário como <see cref="UserDto" />, ou <c>User.NotFound</c>.</summary>
/// <remarks>
///     <para>
///         Um query handler: depende só de <see cref="IUserQueries" />, nunca do repositório
///         nem da unit of work (um teste de arquitetura garante isso). O lado de leitura projeta direto
///         para <see cref="UserDto" />, então nenhum agregado <c>User</c> é montado e nada é rastreado.
///     </para>
///     <para>
///         Quem chama o recebe envolvido em <c>LoggingDecorator</c> → <c>AuthorizationDecorator</c> → <c>ValidationDecorator</c>, então
///         o <see cref="GetUserByIdQueryValidator" /> já recusou <see cref="Guid.Empty" />
///         quando <see cref="Handle" /> roda. O controller responde 200 com o usuário, ou 404 com
///         <c>User.NotFound</c>.
///     </para>
/// </remarks>
public sealed class GetUserByIdQueryHandler(IUserQueries userQueries) :
    IRequestHandler<GetUserByIdQuery, Result<UserDto>>
{
    public async Task<Result<UserDto>> Handle(
        GetUserByIdQuery request,
        CancellationToken cancellationToken)
    {
        // null significa "nenhum usuário com este id": o lado de leitura não decide o que isso significa.
        UserDto? user = await userQueries.GetByIdAsync(request.Id, cancellationToken);

        if (user is null)
        {
            // Aqui vira uma falha esperada, não uma exceção: o Error converte implicitamente
            // num Result<UserDto> de falha, e o controller o converte em 404.
            return Errors.Users.UserNotFound;
        }

        // O UserDto converte implicitamente num Result<UserDto> de sucesso.
        return user;
    }
}
