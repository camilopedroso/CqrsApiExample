using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CqrsApiExample.Api.Common.Authentication;

/// <summary>
///     Escolhe quem valida o token bearer de uma requisição: o validador do
///     token próprio da API ou o do Microsoft Entra ID.
/// </summary>
/// <remarks>
///     <para>
///         Por quê: os dois são JWT no mesmo header <c>Authorization</c>.
///         Em vez de tentar validar com os dois (dois logs de falha, dois
///         <c>WWW-Authenticate</c>), o emissor (<c>iss</c>) decide qual
///         roda.
///     </para>
///     <para>
///         Segurança: o emissor é lido <b>sem</b> verificar a assinatura, só
///         para escolher o caminho. Quem verifica tudo é o validador escolhido;
///         um token forjado com o <c>iss</c> do Entra só é mandado para a
///         validação do Entra, que o recusa.
///     </para>
///     <para>
///         Onde é usado: o policy scheme <see cref="PolicyScheme"/>, que é o
///         scheme padrão da API (<c>AddAuthentication</c> em
///         <c>Api/DependencyInjection.cs</c>).
///     </para>
/// </remarks>
internal static class BearerSchemeSelector
{
    /// <summary>
    ///     O scheme padrão: só encaminha para um dos dois abaixo.
    /// </summary>
    public const string PolicyScheme = "LocalOrEntraId";

    /// <summary>O validador dos tokens emitidos pelo Entra ID.</summary>
    public const string EntraIdScheme = "EntraId";

    /// <summary>O validador dos tokens emitidos pela própria API.</summary>
    public const string LocalScheme = JwtBearerDefaults.AuthenticationScheme;

    private const string BearerPrefix = "Bearer ";

    public static string Select(string? authorizationHeader,
                                EntraIdOptions entraId)
    {
        // Sem Entra configurado, ou sem token: o caminho de sempre (o 401
        // continua com "WWW-Authenticate: Bearer").
        if (!entraId.IsConfigured)
        {
            return LocalScheme;
        }

        string? issuer = ReadIssuer(authorizationHeader);
        bool isEntraIdToken = string.Equals(issuer,
                                            entraId.Issuer,
                                            StringComparison.Ordinal);

        string scheme = isEntraIdToken ? EntraIdScheme : LocalScheme;

        return scheme;
    }

    /// <summary>
    ///     O <c>iss</c> do token, sem validar nada; <see langword="null"/>
    ///     quando não há um JWT legível.
    /// </summary>
    private static string? ReadIssuer(string? authorizationHeader)
    {
        bool hasBearer = authorizationHeader is not null &&
                         authorizationHeader.StartsWith(
                             BearerPrefix,
                             StringComparison.OrdinalIgnoreCase);

        if (!hasBearer)
        {
            return null;
        }

        string token = authorizationHeader![BearerPrefix.Length..].Trim();
        JsonWebTokenHandler handler = new();

        if (!handler.CanReadToken(token))
        {
            return null;
        }

        try
        {
            JsonWebToken jwt = handler.ReadJsonWebToken(token);
            string issuer = jwt.Issuer;

            return issuer;
        }
        catch (Exception ex) when (ex is ArgumentException
                                      or SecurityTokenException)
        {
            // Partes em Base64 ou JSON inválidos: não é um token do Entra.
            // O validador local o recusa com 401, em vez de virar um 500.
            return null;
        }
    }
}
