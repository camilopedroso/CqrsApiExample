using CqrsApiExample.Domain.UserAggregate;

namespace CqrsApiExample.Application.Users;

/// <summary>
///     Read model devolvido pelos commands e queries de usuários, para que a entidade
///     de domínio nunca saia da camada de aplicação.
/// </summary>
public sealed record UserDto(
    Guid Id,
    string Name,
    string Surname,
    string Email)
{
    public static UserDto From(User user)
    {
        // O read model expõe o email como texto: o value object fica no
        // domínio.
        var dto = new UserDto(
            user.Id, user.Name, user.Surname, user.Email.Value);
        return dto;
    }
}
