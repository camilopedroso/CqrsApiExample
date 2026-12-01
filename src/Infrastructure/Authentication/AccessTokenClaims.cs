using Microsoft.IdentityModel.JsonWebTokens;

namespace CqrsApiExample.Infrastructure.Authentication;

/// <summary>
///     As claims que um token de acesso carrega, pelo nome. Compartilhadas pelo emissor
///     (<c>JwtAccessTokenIssuer</c>) e pela API, que as lê de volta
///     (<c>HttpContextCurrentUser</c>, as opções do bearer), para os dois lados concordarem.
/// </summary>
/// <remarks>
///     A API define <c>MapInboundClaims = false</c>, então esses nomes curtos chegam sem mudança,
///     em vez de serem renomeados para as URIs longas do WS-*.
/// </remarks>
public static class AccessTokenClaims
{
    /// <summary>O id do usuário (<c>sub</c>, RFC 7519).</summary>
    public const string Subject = JwtRegisteredClaimNames.Sub;

    /// <summary>Um id único do próprio token (<c>jti</c>, RFC 7519).</summary>
    public const string TokenId = JwtRegisteredClaimNames.Jti;

    /// <summary>O papel do usuário pelo nome (<c>Member</c>, <c>Admin</c>); veja <c>UserRole</c>.</summary>
    public const string Role = "role";
}
