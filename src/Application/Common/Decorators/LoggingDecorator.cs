using System.Diagnostics;
using CqrsApiExample.Application.Common.Messaging;
using CqrsApiExample.Domain.Common.Results;
using Microsoft.Extensions.Logging;

namespace CqrsApiExample.Application.Common.Decorators;

/// <summary>
///     Loga quanto tempo cada request levou e, quando ele falha, os seus
///     códigos de erro. O request em si não é logado porque pode conter
///     dados pessoais. As exceções ficam com o handler global de exceções,
///     para que não sejam logadas duas vezes.
/// </summary>
/// <remarks>
///     <para>
///         Este é o decorator mais externo: <c>AddRequestHandlers</c>
///         monta a cadeia <c>LoggingDecorator → AuthorizationDecorator →
///         ValidationDecorator → handler</c>, então o tempo medido inclui a
///         autorização e a validação, e um request recusado por qualquer
///         uma delas é logado aqui como falha, com os seus códigos
///         (<c>Auth.Forbidden</c>, <c>User.InvalidName</c>...).
///     </para>
///     <para>
///         A restrição <c>TResult : IFailureResult&lt;TResult&gt;</c> é o
///         que permite a esta classe genérica ler
///         <see cref="IFailureResult{TSelf}.IsError" /> e
///         <see cref="IFailureResult{TSelf}.Errors" /> sem conhecer o tipo
///         do valor do <c>Result&lt;T&gt;</c>.
///     </para>
/// </remarks>
public sealed class LoggingDecorator<TRequest, TResult>(
    IRequestHandler<TRequest, TResult> innerHandler,
    ILogger<LoggingDecorator<TRequest, TResult>> logger)
    : IRequestHandler<TRequest, TResult>
    where TRequest : IRequest<TResult>
    where TResult : IFailureResult<TResult>
{
    public async Task<TResult> Handle(
        TRequest request, CancellationToken cancellationToken)
    {
        // segue como uma pipeline, indo e voltando.
        // Só o nome do tipo (por exemplo "CreateUserCommand") é logado,
        // nunca os valores do request.
        string requestName = typeof(TRequest).Name;

        // Um timestamp cru em vez de uma instância de Stopwatch: nada é
        // alocado por request.
        long startedAt = Stopwatch.GetTimestamp();

        // Sem try/catch: uma exceção sobe direto até o
        // GlobalExceptionHandler, que a loga uma vez, com o stack trace.
        // Capturá-la aqui logaria a mesma falha duas vezes.
        // aqui, o innerHandler é o AuthorizationDecorator.
        TResult result = await innerHandler.Handle(request, cancellationToken);

        // aqui começa a "volta" do request.
        double elapsedMs =
            Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;

        if (result.IsError)
        {
            // Uma falha esperada (validação, não encontrado, conflito) é
            // Warning, não Error: a API respondeu corretamente com um 4xx.
            // Só os códigos (Area.Name) são logados, porque as descrições
            // podem repetir o que o cliente enviou.
            string[] errorCodes =
                [.. result.Errors.Select(error => error.Code)];

            // Logging estruturado: cada {Placeholder} vira uma propriedade
            // nomeada da entrada de log, e o array é escrito como uma lista
            // separada por vírgulas. Os nomes dos placeholders ficam em
            // inglês: são as chaves que as ferramentas de log consultam.
            logger.LogWarning(
                "{RequestName} falhou em {ElapsedMs:0.0} ms com {ErrorCodes}",
                requestName,
                elapsedMs,
                errorCodes);
        }
        else
        {
            logger.LogInformation(
                "{RequestName} concluído em {ElapsedMs:0.0} ms",
                requestName,
                elapsedMs);
        }

        // O resultado passa sem mudança: este decorator só observa.
        return result;
    }
}
