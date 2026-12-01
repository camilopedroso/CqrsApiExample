namespace CqrsApiExample.Application.Common.Interfaces.Authentication;

/// <summary>Quem está fazendo o request atual, no que a Application precisa saber.</summary>
/// <remarks>
///     <para>
///         A API a implementa a partir do access token validado (<c>HttpContextCurrentUser</c>), então
///         handlers e decorators nunca mexem em <c>HttpContext</c> nem em claims. Fora de um request (o
///         background service do outbox, um teste) não há usuário: <see cref="IsAuthenticated"/> é
///         <see langword="false"/> e <see cref="Id"/> é <see langword="null"/>.
///     </para>
///     <para>
///         Usada pelo <c>AuthorizationDecorator</c> para aplicar as regras que cada request declara
///         (<c>IAdminOnlyRequest</c>, <c>IOwnerOrAdminRequest</c>).
///     </para>
/// </remarks>
public interface ICurrentUser
{
    /// <summary>Se o request traz um access token válido.</summary>
    bool IsAuthenticated { get; }

    /// <summary>O id do usuário (a claim <c>sub</c> do token), ou <see langword="null"/> quando anônimo.</summary>
    Guid? Id { get; }

    /// <summary>Se o token traz <paramref name="role"/> na sua claim <c>role</c>.</summary>
    /// <param name="role">
    ///     O nome de um papel, como <c>UserRole.ToString()</c> o devolve. Um nome, não o enum, para que a API possa
    ///     implementar isto sem depender do agregado de usuário do domínio (uma regra de arquitetura).
    /// </param>
    bool IsInRole(string role);
}
