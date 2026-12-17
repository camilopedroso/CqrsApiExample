namespace CqrsApiExample.Api.Common.Authentication;

/// <summary>
///     Nomes de claims dos tokens de acesso do Microsoft Entra ID (v2) que a
///     API lê.
/// </summary>
internal static class EntraIdClaims
{
    /// <summary>
    ///     O id do objeto (usuário ou aplicação) no tenant. Um GUID, mas não
    ///     é o id de um usuário da API.
    /// </summary>
    public const string ObjectId = "oid";

    /// <summary>
    ///     As app roles atribuídas a quem chama (um array; por exemplo
    ///     <c>["Admin"]</c>).
    /// </summary>
    public const string Roles = "roles";
}
