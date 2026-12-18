using CqrsApiExample.Application.Common.Authentication;
using CqrsApiExample.Application.Common.Authorization;
using CqrsApiExample.Application.Common.Interfaces.Authentication;
using CqrsApiExample.Application.Common.Messaging;
using CqrsApiExample.Domain.Common.Results;
using CqrsApiExample.Domain.UserAggregate;

namespace CqrsApiExample.Application.Common.Decorators;

/// <summary>
///     Aplica a regra de autorização que um request declara
///     (<see cref="IAdminOnlyRequest"/>, <see cref="IOwnerOrAdminRequest"/>)
///     e devolve <c>Auth.Forbidden</c> em vez de chamar o próximo handler
///     quando o usuário atual não pode fazê-lo.
/// </summary>
/// <remarks>
///     <para>
///         Fica entre o <see cref="LoggingDecorator{TRequest, TResult}"/> e
///         o <see cref="ValidationDecorator{TRequest, TResult}"/>
///         (<c>Logging → Authorization → Validation → handler</c>): um
///         request recusado ainda é logado com o seu código de erro, e quem
///         não pode fazer um request não descobre nada pelos seus erros de
///         validação.
///     </para>
///     <para>
///         A camada HTTP só sabe se há um token válido (a fallback
///         policy). Qual usuário pode ver quais dados é uma regra de
///         negócio, então fica aqui, junto dos casos de uso, e vale para
///         qualquer um que chame os handlers, não só para os controllers.
///         Requests sem marcador passam direto (cadastro, login).
///     </para>
///     <para>
///         Como o decorator de validação, devolve um resultado de falha
///         pelo static abstract <c>TResult.Failure</c>, nunca uma exceção.
///     </para>
/// </remarks>
public sealed class AuthorizationDecorator<TRequest, TResult>(
    IRequestHandler<TRequest, TResult> innerHandler,
    ICurrentUser currentUser)
    : IRequestHandler<TRequest, TResult>
    where TRequest : IRequest<TResult>
    where TResult : IFailureResult<TResult>
{
    public async Task<TResult> Handle(
        TRequest request, CancellationToken cancellationToken)
    {
        Error? error = Authorize(request);

        if (error is not null)
        {
            Error[] errors = [error];

            return TResult.Failure(errors);
        }

        // aqui, o innerHandler é o ValidationDecorator.
        return await innerHandler.Handle(request, cancellationToken);
    }

    /// <summary>
    ///     O motivo pelo qual o request é recusado, ou
    ///     <see langword="null"/> quando ele pode seguir.
    /// </summary>
    private Error? Authorize(TRequest request)
    {
        bool hasRule = request is IAdminOnlyRequest or IOwnerOrAdminRequest;

        if (!hasRule)
        {
            return null;
        }

        if (!currentUser.IsAuthenticated)
        {
            return AuthErrors.NotAuthenticated;
        }

        // Um administrador passa por todas as regras que existem hoje.
        string adminRole = UserRole.Admin.ToString();

        if (currentUser.IsInRole(adminRole))
        {
            return null;
        }

        bool isOwner = request is IOwnerOrAdminRequest ownedRequest
                       && ownedRequest.OwnerId == currentUser.Id;

        return isOwner ? null : AuthErrors.Forbidden;
    }
}
