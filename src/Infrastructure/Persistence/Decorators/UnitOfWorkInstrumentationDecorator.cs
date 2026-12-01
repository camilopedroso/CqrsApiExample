using CqrsApiExample.Application.Common.Interfaces.Persistence;
using CqrsApiExample.Infrastructure.Persistence.Instrumentation;

namespace CqrsApiExample.Infrastructure.Persistence.Decorators;

/// <summary>
///     Mede o tempo de cada commit da <see cref="IUnitOfWork"/> do provider configurado
///     (EF Core ou ADO.NET), por meio do <see cref="PersistenceInstrumentation"/>.
/// </summary>
/// <remarks>
///     Registrado à mão no <c>AddPersistence</c> (<c>AddInstrumentationDecorators</c>): a
///     aplicação pede uma <see cref="IUnitOfWork"/> e recebe este decorator, com a unit of work
///     do provider dentro. Os handlers de comando nunca sabem que ele está ali.
///     <para>
///         Cada commit vira uma linha de log
///         (<c>Persistência Ado UnitOfWork.SaveChanges succeeded em 3.456 ms</c>) e uma
///         medição no histograma <c>cqrsapi.persistence.operation.duration</c>, com as tags
///         provider, operation e outcome (succeeded, failed ou cancelled). O decorator só
///         mede: as exceções passam sem mudança. Um email duplicado, por exemplo, ainda
///         chega ao handler como <c>UniqueConstraintViolationException</c> (e vira um 409),
///         e é registrado aqui como <c>failed</c>.
///     </para>
///     <para>
///         Esta é a medição que mais diz sobre os dois providers: cobre a gravação inteira,
///         os agregados e suas linhas do outbox numa só transação, incluindo as retentativas
///         depois de uma falha transitória. É nela que a comparação EF Core / ADO.NET mais se apoia.
///     </para>
/// </remarks>
internal sealed class UnitOfWorkInstrumentationDecorator(
    IUnitOfWork inner,
    PersistenceInstrumentation instrumentation) : IUnitOfWork
{
    // A tag "operation" dos logs e da métrica: <interface sem I>.<método sem Async>.
    // Dashboards e consultas filtram por esses valores, então trate-os como um contrato.
    private const string SaveChangesOperation = "UnitOfWork.SaveChanges";

    /// <summary>A implementação do provider que está sendo medida (exposta para os testes de DI).</summary>
    public IUnitOfWork Inner => inner;

    /// <summary>
    ///     Mede o commit inteiro: a conversão dos eventos de domínio em linhas do outbox e depois a
    ///     transação (o SaveChanges do EF Core ou o lote da AdoUnitOfWork), com as retentativas.
    /// </summary>
    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        return instrumentation.MeasureAsync(SaveChangesOperation, CallInner);

        // A chamada real, executada (e medida) pelo MeasureAsync.
        Task CallInner() => inner.SaveChangesAsync(cancellationToken);
    }
}
