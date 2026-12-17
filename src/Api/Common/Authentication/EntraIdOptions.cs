namespace CqrsApiExample.Api.Common.Authentication;

/// <summary>
///     O registro da API no Microsoft Entra ID (seção <c>EntraId</c>), para a
///     API aceitar também tokens emitidos pelo Entra, além dos próprios.
/// </summary>
/// <remarks>
///     <para>
///         Por quê: outros sistemas (ou usuários da empresa) chamam a API com
///         um token do Entra, sem login próprio. O papel vem de uma app role
///         (<c>Admin</c>), atribuída no Entra.
///     </para>
///     <para>
///         Opcional: sem <see cref="TenantId"/> e <see cref="ClientId"/>
///         (máquina local, testes) só o token próprio é aceito.
///     </para>
///     <para>
///         Onde é usado: <c>AddAuthentication</c> em
///         <c>Api/DependencyInjection.cs</c> e
///         <see cref="BearerSchemeSelector"/>.
///     </para>
/// </remarks>
public sealed class EntraIdOptions
{
    public const string SectionName = "EntraId";

    /// <summary>O id do diretório (tenant) que emite os tokens.</summary>
    public string TenantId { get; set; } = "";

    /// <summary>
    ///     O client id do registro da API: é a audiência (<c>aud</c>) dos
    ///     tokens v2 emitidos para ela.
    /// </summary>
    public string ClientId { get; set; } = "";

    /// <summary>O endpoint de login da nuvem pública do Azure.</summary>
    public string Instance { get; set; } = "https://login.microsoftonline.com/";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(TenantId) &&
        !string.IsNullOrWhiteSpace(ClientId);

    /// <summary>
    ///     O emissor (<c>iss</c>) dos tokens v2 do tenant, e também a
    ///     authority de onde vêm as chaves públicas que os assinam.
    /// </summary>
    public string Issuer => $"{Instance}{TenantId}/v2.0";
}
