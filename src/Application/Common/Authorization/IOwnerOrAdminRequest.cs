namespace CqrsApiExample.Application.Common.Authorization;

/// <summary>
///     Um request sobre os dados de um usuário: esse usuário pode fazê-lo, e um administrador também.
/// </summary>
/// <remarks>
///     É autorização baseada em recurso: a decisão depende dos dados de que o request trata,
///     não só de quem está pedindo. O <c>AuthorizationDecorator</c> compara <see cref="OwnerId"/> com o
///     id de quem chama e responde <c>Auth.Forbidden</c> (403) quando são diferentes, exista ou não
///     esse usuário, então um 403 nunca confirma um id.
/// </remarks>
public interface IOwnerOrAdminRequest
{
    /// <summary>O id do usuário cujos dados o request lê ou altera.</summary>
    Guid OwnerId { get; }
}
