using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace CqrsApiExample.Infrastructure.Authentication;

/// <summary>
///     A seção de configuração <c>Jwt</c>: compartilhada pelo emissor (<c>JwtAccessTokenIssuer</c>)
///     e pela API, que valida os tokens recebidos com os mesmos valores.
/// </summary>
/// <remarks>
///     O <c>appsettings.json</c> tem o issuer e a audience, mas não a chave de assinatura, de propósito
///     (como a connection string): cada ambiente precisa informar a sua, por exemplo em
///     <c>Jwt__SigningKey</c>. Development tem uma chave só local no <c>appsettings.Development.json</c>.
///     Os valores são validados quando a aplicação inicia (<c>ValidateOnStart</c>), então uma chave
///     ausente ou curta a para na hora, em vez de falhar no primeiro login.
/// </remarks>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    /// <summary>O HMAC-SHA256 precisa de uma chave de pelo menos 256 bits.</summary>
    public const int MinimumSigningKeyBytes = 32;

    /// <summary>Quem emite os tokens (a claim <c>iss</c>). A API só aceita este issuer.</summary>
    public string Issuer { get; set; } = "";

    /// <summary>Para quem são os tokens (a claim <c>aud</c>). A API só aceita esta audience.</summary>
    public string Audience { get; set; } = "";

    /// <summary>
    ///     A chave simétrica que assina e valida os tokens (HS256). Quem a tiver pode emitir
    ///     tokens válidos, então trate-a como uma senha: mantenha-a fora do controle de versão.
    /// </summary>
    public string SigningKey { get; set; } = "";

    /// <summary>
    ///     Por quanto tempo um token de acesso vale. Curto, porque um JWT não pode ser revogado antes
    ///     de expirar: um token roubado funciona até lá.
    /// </summary>
    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(30);

    /// <summary>A chave montada a partir de <see cref="SigningKey"/> (seus bytes em UTF-8).</summary>
    public SymmetricSecurityKey CreateSigningKey()
    {
        byte[] keyBytes = Encoding.UTF8.GetBytes(SigningKey);
        SymmetricSecurityKey key = new(keyBytes);

        return key;
    }

    internal bool HasValidSigningKey() => Encoding.UTF8.GetByteCount(SigningKey) >= MinimumSigningKeyBytes;
}
