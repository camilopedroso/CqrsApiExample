using CqrsApiExample.Domain.UserAggregate;

namespace CqrsApiExample.Application.Auth;

/// <summary>
///     O que o login precisa saber sobre um usuário: quem ele é e o hash da sua senha.
/// </summary>
/// <remarks>
///     Um read model próprio, separado do <c>UserDto</c>, para que o hash nunca passe pelos
///     read models que a API devolve. Só o login o lê
///     (<c>IUserQueries.GetCredentialsByEmailAsync</c>).
/// </remarks>
/// <param name="Id">O id do usuário; vira a claim <c>sub</c> do token.</param>
/// <param name="PasswordHash">O hash gravado, conferido com <c>IPasswordHasher.Verify</c>.</param>
/// <param name="Role">O papel do usuário; vira a claim <c>role</c> do token.</param>
public sealed record UserCredentialsDto(Guid Id, string PasswordHash, UserRole Role);
