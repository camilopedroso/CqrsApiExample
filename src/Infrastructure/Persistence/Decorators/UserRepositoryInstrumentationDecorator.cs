using CqrsApiExample.Application.Common.Interfaces.Persistence;
using CqrsApiExample.Domain.UserAggregate;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;
using CqrsApiExample.Infrastructure.Persistence.Instrumentation;

namespace CqrsApiExample.Infrastructure.Persistence.Decorators;

/// <summary>
///     Mede o tempo de cada chamada a <see cref="IUserRepository"/> do provider configurado
///     (EF Core ou ADO.NET), por meio do <see cref="PersistenceInstrumentation"/>.
/// </summary>
/// <remarks>
///     Registrado à mão no <c>AddPersistence</c> (<c>AddInstrumentationDecorators</c>): a
///     aplicação pede um <see cref="IUserRepository"/> e recebe este decorator, com o
///     repositório do provider dentro. O <c>CreateUserCommandHandler</c> nunca sabe que ele está ali.
///     <para>
///         Cada chamada vira uma linha de log
///         (<c>Persistência EfCore UserRepository.ExistsByEmail succeeded em 1.234 ms</c>) e uma
///         medição no histograma <c>cqrsapi.persistence.operation.duration</c>, com as tags
///         provider, operation e outcome (succeeded, failed ou cancelled). O decorator só
///         mede: as exceções passam sem mudança, e o handler global de exceções as loga.
///     </para>
///     <para>
///         Medir aqui, fora dos providers, é o que torna justa a comparação EF Core / ADO.NET:
///         os dois são medidos pelo mesmo código, no mesmo ponto.
///     </para>
/// </remarks>
internal sealed class UserRepositoryInstrumentationDecorator(IUserRepository inner,
                                                             PersistenceInstrumentation instrumentation)
    : IUserRepository
{
    // A tag "operation" dos logs e da métrica: <interface sem I>.<método sem Async>.
    // Dashboards e consultas filtram por esses valores, então trate-os como um contrato.
    private const string GetByIdOperation = "UserRepository.GetById";
    private const string ExistsByEmailOperation = "UserRepository.ExistsByEmail";
    private const string AddOperation = "UserRepository.Add";

    /// <summary>A implementação do provider que está sendo medida (exposta para os testes de DI).</summary>
    public IUserRepository Inner => inner;

    /// <summary>
    ///     Mede a leitura do usuário e a conversão em agregado, até ele chegar.
    /// </summary>
    public Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return instrumentation.MeasureAsync(GetByIdOperation, CallInner);

        // A chamada real, executada (e medida) pelo MeasureAsync.
        Task<User?> CallInner() => inner.GetByIdAsync(id, cancellationToken);
    }

    /// <summary>
    ///     Mede a ida e volta ao banco da checagem de email duplicado, até o resultado chegar.
    /// </summary>
    public Task<bool> ExistsByEmailAsync(
        Email email, CancellationToken cancellationToken)
    {
        return instrumentation.MeasureAsync(ExistsByEmailOperation, CallInner);

        // A chamada real, executada (e medida) pelo MeasureAsync.
        Task<bool> CallInner() => inner.ExistsByEmailAsync(email, cancellationToken);
    }

    /// <summary>
    ///     Mede só a parte em memória: nenhum dos providers toca no banco no Add
    ///     (os dois guardam o usuário no AggregateChangeSet). O insert
    ///     é medido pelo <c>UnitOfWorkInstrumentationDecorator</c> como UnitOfWork.SaveChanges.
    /// </summary>
    public void Add(User user)
    {
        instrumentation.Measure(AddOperation, CallInner);

        // A chamada real, executada (e medida) pelo Measure.
        void CallInner() => inner.Add(user);
    }
}
