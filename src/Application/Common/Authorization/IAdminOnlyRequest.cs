namespace CqrsApiExample.Application.Common.Authorization;

/// <summary>Um request que só administradores podem fazer, como listar todos os usuários.</summary>
/// <remarks>
///     Um marcador: o <c>AuthorizationDecorator</c> responde <c>Auth.Forbidden</c> (403) a qualquer outro,
///     antes de o validator ou o handler rodarem. A regra fica no tipo do request, então ler o
///     request diz quem pode enviá-lo.
/// </remarks>
public interface IAdminOnlyRequest;
