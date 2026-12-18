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
        // O read model expõe os valores como texto: os value objects ficam
        // no domínio.
        var dto = new UserDto(
            user.Id, user.Name.Value, user.Surname.Value, user.Email.Value);
        return dto;
    }
}
