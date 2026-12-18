using CqrsApiExample.Application.Auth;
using CqrsApiExample.Application.Common.Interfaces.Persistence;
using CqrsApiExample.Application.Common.Paging;
using CqrsApiExample.Application.Users;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;
using CqrsApiExample.Infrastructure.Persistence.Instrumentation;

namespace CqrsApiExample.Infrastructure.Persistence.Decorators;

/// <summary>
///     Mede o tempo de cada chamada a <see cref="IUserQueries"/> do provider configurado
///     (EF Core ou ADO.NET), por meio do <see cref="PersistenceInstrumentation"/>.
/// </summary>
/// <remarks>
///     Registrado à mão no <c>AddPersistence</c> (<c>AddInstrumentationDecorators</c>): a
///     aplicação pede um <see cref="IUserQueries"/> e recebe este decorator, com as queries do
///     provider dentro. Os handlers de query nunca sabem que ele está ali.
///     <para>
///         Cada chamada vira uma linha de log
///         (<c>Persistência Ado UserQueries.GetPage succeeded em 1.234 ms</c>) e uma
///         medição no histograma <c>cqrsapi.persistence.operation.duration</c>, com as tags
///         provider, operation e outcome (succeeded, failed ou cancelled). O decorator só
///         mede: as exceções passam sem mudança, e o handler global de exceções as loga.
///     </para>
///     <para>
///         Estes são os números do lado de leitura: projeções direto para <see cref="UserDto"/>, sem
///         change tracking, então mostram o custo puro da query e do mapeamento de cada provider.
///     </para>
/// </remarks>
internal sealed class UserQueriesInstrumentationDecorator(IUserQueries inner,
                                                          PersistenceInstrumentation instrumentation)
    : IUserQueries
{
    // A tag "operation" dos logs e da métrica: <interface sem I>.<método sem Async>.
    // Dashboards e consultas filtram por esses valores, então trate-os como um contrato.
    private const string GetPageOperation = "UserQueries.GetPage";
    private const string GetByIdOperation = "UserQueries.GetById";
    private const string GetCredentialsByEmailOperation = "UserQueries.GetCredentialsByEmail";

    /// <summary>A implementação do provider que está sendo medida (exposta para os testes de DI).</summary>
    public IUserQueries Inner => inner;

    /// <summary>
    ///     Mede a contagem, a query da página e o mapeamento das linhas, até a página estar na memória.
    /// </summary>
    public Task<PagedResult<UserDto>> GetPageAsync(int page, int pageSize, CancellationToken cancellationToken)
    {
        return instrumentation.MeasureAsync(GetPageOperation, CallInner);

        // A chamada real, executada (e medida) pelo MeasureAsync.
        Task<PagedResult<UserDto>> CallInner() => inner.GetPageAsync(page, pageSize, cancellationToken);
    }

    /// <summary>
    ///     Mede a busca pela chave primária. Um id que não existe ainda conta como <c>succeeded</c>:
    ///     a query rodou e retornou <c>null</c>; o handler transforma isso em User.NotFound.
    /// </summary>
    public Task<UserDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return instrumentation.MeasureAsync(GetByIdOperation, CallInner);

        // A chamada real, executada (e medida) pelo MeasureAsync.
        Task<UserDto?> CallInner() => inner.GetByIdAsync(id, cancellationToken);
    }

    /// <summary>
    ///     Mede a busca do login por email (o índice único). Um email desconhecido ainda conta como
    ///     <c>succeeded</c>; o handler o transforma em Auth.InvalidCredentials.
    /// </summary>
    public Task<UserCredentialsDto?> GetCredentialsByEmailAsync(
        Email email, CancellationToken cancellationToken)
    {
        return instrumentation.MeasureAsync(GetCredentialsByEmailOperation, CallInner);

        // A chamada real, executada (e medida) pelo MeasureAsync.
        Task<UserCredentialsDto?> CallInner() => inner.GetCredentialsByEmailAsync(email, cancellationToken);
    }
}
