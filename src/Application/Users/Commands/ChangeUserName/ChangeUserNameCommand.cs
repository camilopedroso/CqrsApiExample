using CqrsApiExample.Application.Common.Authorization;
using CqrsApiExample.Application.Common.Messaging;
using CqrsApiExample.Domain.Common.Results;

namespace CqrsApiExample.Application.Users.Commands.ChangeUserName;

/// <summary>Troca o nome e o sobrenome de um usuário que já existe.</summary>
/// <remarks>
///     <para>
///         O <c>UsersController</c> o monta para
///         <c>PUT /api/users/{id}/name</c>: o id vem da rota, o nome e o
///         sobrenome do corpo <c>ChangeUserNameRequest</c>.
///     </para>
///     <para>
///         O exemplo completo do lado de escrita sobre um usuário existente:
///         o handler carrega o agregado pelo repositório, chama o método do
///         domínio e confirma com a unit of work, que grava só o que mudou.
///     </para>
///     <para>
///         Um usuário só pode mudar o próprio nome; um administrador pode
///         mudar o de qualquer um (<see cref="IOwnerOrAdminRequest" />).
///         Qualquer outro recebe <c>Auth.Forbidden</c> (403), mesmo para um
///         id que não existe.
///     </para>
/// </remarks>
/// <param name="Id">O id do usuário.</param>
/// <param name="Name">O novo nome.</param>
/// <param name="Surname">O novo sobrenome.</param>
public sealed record ChangeUserNameCommand(
    Guid Id,
    string Name,
    string Surname) : ICommand<Result<UserDto>>, IOwnerOrAdminRequest
{
    // O usuário que está sendo alterado é aquele que a regra protege.
    public Guid OwnerId => Id;
}
