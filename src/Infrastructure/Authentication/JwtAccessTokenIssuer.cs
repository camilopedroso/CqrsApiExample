using CqrsApiExample.Application.Auth;
using CqrsApiExample.Application.Common.Interfaces.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CqrsApiExample.Infrastructure.Authentication;

/// <summary>
///     Emite tokens de acesso como JWTs assinados com HMAC-SHA256, com o issuer, a audience,
///     a chave e a validade de <see cref="JwtOptions"/>.
/// </summary>
/// <remarks>
///     O token carrega o mínimo possível: quem é o usuário (<c>sub</c>), seu papel
///     (<c>role</c>), um id único (<c>jti</c>) e os horários padrão. Um JWT é só assinado, não
///     criptografado, então quem o tiver pode ler suas claims; dados pessoais ficam de fora.
///     Os horários vêm do <see cref="TimeProvider"/>, então os testes podem emitir tokens em qualquer instante.
/// </remarks>
internal sealed class JwtAccessTokenIssuer(IOptions<JwtOptions> options, TimeProvider timeProvider) : IAccessTokenIssuer
{
    // Thread-safe e sem estado: uma instância atende todas as chamadas.
    private static readonly JsonWebTokenHandler TokenHandler = new();

    public AccessTokenDto Issue(UserCredentialsDto user)
    {
        JwtOptions jwt = options.Value;

        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        DateTime expiresAt = now + jwt.AccessTokenLifetime;

        SymmetricSecurityKey signingKey = jwt.CreateSigningKey();
        SigningCredentials signingCredentials = new(signingKey, SecurityAlgorithms.HmacSha256);

        Dictionary<string, object> claims = new()
        {
            [AccessTokenClaims.Subject] = user.Id.ToString(),
            [AccessTokenClaims.TokenId] = Guid.NewGuid().ToString(),
            // O papel no momento deste login: uma mudança vale quando o usuário fizer login de novo.
            [AccessTokenClaims.Role] = user.Role.ToString()
        };

        SecurityTokenDescriptor descriptor = new()
        {
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            Claims = claims,
            IssuedAt = now,
            NotBefore = now,
            Expires = expiresAt,
            SigningCredentials = signingCredentials
        };

        string token = TokenHandler.CreateToken(descriptor);

        AccessTokenDto accessToken = new(token, jwt.AccessTokenLifetime);

        return accessToken;
    }
}
