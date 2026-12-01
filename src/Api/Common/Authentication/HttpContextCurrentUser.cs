using System.Security.Claims;
using CqrsApiExample.Application.Common.Interfaces.Authentication;
using CqrsApiExample.Infrastructure.Authentication;

namespace CqrsApiExample.Api.Common.Authentication;

/// <summary>
///     <see cref="ICurrentUser"/> lido do token de acesso já validado da requisição, para a
///     Application nunca ver <c>HttpContext</c> nem claims.
/// </summary>
/// <remarks>
///     <para>
///         Quando isto é lido, o handler JWT bearer já conferiu a assinatura, o issuer, a audience e a
///         validade; aqui só se traduzem as claims (<c>sub</c>, <c>role</c>) para os termos da
///         Application.
///     </para>
///     <para>
///         Um singleton que lê a requisição do ambiente a cada acesso, pelo <see cref="IHttpContextAccessor"/>. Sem requisição
///         (o background service do outbox roda handlers fora de uma) o usuário é anônimo.
///     </para>
/// </remarks>
internal sealed class HttpContextCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => httpContextAccessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated ?? false;

    public Guid? Id
    {
        get
        {
            string? subject = Principal?.FindFirstValue(AccessTokenClaims.Subject);

            // Um token válido sempre tem um subject GUID; qualquer outra coisa conta como nenhum usuário.
            bool parsed = Guid.TryParse(subject, out Guid id);

            return IsAuthenticated && parsed ? id : null;
        }
    }

    public bool IsInRole(string role)
    {
        // As opções do bearer definem RoleClaimType como "role", então o IsInRole lê essa claim.
        return IsAuthenticated && Principal!.IsInRole(role);
    }
}
