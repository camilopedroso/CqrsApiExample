using CqrsApiExample.Application.Common.Authentication;
using CqrsApiExample.Application.Common.Interfaces.Authentication;
using CqrsApiExample.Application.Common.Interfaces.Persistence;
using CqrsApiExample.Application.Common.Messaging;
using CqrsApiExample.Domain.Common.Results;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;

namespace CqrsApiExample.Application.Auth.Commands.Login;

/// <summary>
///     Confere a senha e emite um access token, ou responde
///     <c>Auth.InvalidCredentials</c> sem dizer o que estava errado.
/// </summary>
/// <remarks>
///     <para>
///         Um email desconhecido e uma senha errada recebem o mesmo erro e levam mais ou menos o mesmo tempo:
///         o hasher faz a verificação completa mesmo quando não há hash gravado. Senão, a
///         resposta (ou o tempo que ela leva) contaria a qualquer um quais emails têm conta.
///     </para>
///     <para>
///         Quem chama o recebe envolvido em <c>LoggingDecorator</c> → <c>AuthorizationDecorator</c> → <c>ValidationDecorator</c>, então as
///         tentativas que falham são logadas como <c>LoginCommand falhou ... com Auth.InvalidCredentials</c>,
///         sem o email nem a senha.
///     </para>
/// </remarks>
public sealed class LoginCommandHandler(
    IUserQueries userQueries,
    IPasswordHasher passwordHasher,
    IAccessTokenIssuer accessTokenIssuer) : IRequestHandler<LoginCommand, Result<AccessTokenDto>>
{
    public async Task<Result<AccessTokenDto>> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        // Email.Create normaliza o email como ele foi gravado (sem espaços
        // nas pontas, em minúsculas), então a busca usa a mesma forma.
        Result<Email> emailResult = Email.Create(request.Email);

        // Um email inválido (o validator já os barra) segue o mesmo caminho
        // de um email desconhecido: credentials fica null, o Verify abaixo
        // gasta o mesmo tempo e a resposta é a mesma.
        UserCredentialsDto? credentials = null;

        if (!emailResult.IsError)
        {
            Email email = emailResult.Value;
            credentials = await userQueries.GetCredentialsByEmailAsync(
                email, cancellationToken);
        }

        // null quando o email é desconhecido: o Verify ainda faz o trabalho caro e depois devolve false.
        string? passwordHash = credentials?.PasswordHash;
        bool passwordMatches = passwordHasher.Verify(request.Password, passwordHash);

        if (credentials is null || !passwordMatches)
        {
            return AuthErrors.InvalidCredentials;
        }

        AccessTokenDto accessToken = accessTokenIssuer.Issue(credentials);

        return accessToken;
    }
}
