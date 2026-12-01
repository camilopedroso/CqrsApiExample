using CqrsApiExample.Application.Auth;

namespace CqrsApiExample.Application.Common.Interfaces.Authentication;

/// <summary>Emite o access token que um cliente envia em <c>Authorization: Bearer</c>.</summary>
/// <remarks>
///     Implementado na Infrastructure como um JWT assinado (<c>JwtAccessTokenIssuer</c>). A API
///     valida os mesmos tokens com as mesmas configurações (seção <c>Jwt</c>), então o que este
///     emite é o que a API aceita.
/// </remarks>
public interface IAccessTokenIssuer
{
    /// <summary>Um token para o usuário cujas credenciais acabaram de ser conferidas.</summary>
    AccessTokenDto Issue(UserCredentialsDto user);
}
