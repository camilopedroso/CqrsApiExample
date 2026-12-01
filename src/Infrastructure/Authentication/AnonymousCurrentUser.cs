using CqrsApiExample.Application.Common.Interfaces.Authentication;

namespace CqrsApiExample.Infrastructure.Authentication;

/// <summary>
///     O <see cref="ICurrentUser"/> quando não há requisição nenhuma: os benchmarks, as ferramentas
///     e os testes que usam a Infrastructure sem a API. Ninguém nunca está autenticado.
/// </summary>
/// <remarks>
///     O <c>AddInfrastructure</c> o registra com <c>TryAdd</c>, então a implementação da própria API
///     (registrada antes, pelo <c>AddPresentation</c>) vence sempre que existir.
/// </remarks>
internal sealed class AnonymousCurrentUser : ICurrentUser
{
    public bool IsAuthenticated => false;

    public Guid? Id => null;

    public bool IsInRole(string role) => false;
}
