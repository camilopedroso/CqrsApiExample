using CqrsApiExample.Application.Common.Exceptions;
using CqrsApiExample.Application.Common.Interfaces.Persistence;
using CqrsApiExample.Domain.Common.Models;
using CqrsApiExample.Infrastructure.Outbox;
using CqrsApiExample.Infrastructure.Persistence.DataModels;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace CqrsApiExample.Infrastructure.Persistence;

/// <summary>
///     Confirma as alterações rastreadas e traduz as falhas específicas do provider
///     em exceções que a camada Application entende. Os eventos de domínio levantados
///     pelos agregados salvos são gravados no outbox na mesma transação; o
///     <see cref="OutboxProcessor"/> os trata depois.
/// </summary>
/// <remarks>
///     Implementação EF Core, usada quando <c>Persistence:Provider</c> é <c>EfCore</c>
///     (o padrão); a <c>AdoUnitOfWork</c> dá as mesmas garantias com ADO.NET.
///     Scoped como o <see cref="ApplicationDbContext"/> e o
///     <see cref="AggregateChangeSet"/> que ela compartilha com os
///     repositórios, então confirma tudo o que eles guardaram durante a
///     requisição. Os handlers de comando a chamam explicitamente; os
///     repositórios nunca salvam.
/// </remarks>
internal sealed class UnitOfWork(
    ApplicationDbContext context,
    AggregateChangeSet changes,
    TimeProvider timeProvider) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        List<AggregateRoot> added = [.. changes.Added];
        List<LoadedAggregate> loaded = [.. changes.Loaded];

        // O EF rastreia data models, não agregados: cada agregado novo vira
        // o seu data model aqui, na hora de salvar, para nenhuma mudança
        // feita depois do Add ficar de fora.
        AddDataModels(added);

        // Cada agregado carregado copia os seus valores para o data model
        // rastreado. O EF só marca as colunas que mudaram; se nada mudou, a
        // linha nem é enviada.
        CopyLoadedChanges(loaded);

        // Os eventos dos agregados novos e dos carregados.
        List<AggregateRoot> loadedAggregates = [.. loaded.Select(item => item.Aggregate)];
        List<AggregateRoot> aggregates = [.. added, .. loadedAggregates];

        // Transforma os eventos pendentes em linhas OutboxMessage rastreadas antes de salvar,
        // para o mesmo SaveChanges inseri-las junto com os agregados.
        AddDomainEventsToOutbox(aggregates);

        // O contexto já rastreia os data models novos, então um segundo
        // SaveChangesAsync não pode adicioná-los de novo. Os carregados
        // continuam registrados: o data model rastreado já é o original
        // certo para a próxima comparação.
        changes.ClearAdded();

        try
        {
            // Um único SaveChanges é uma única transação: as alterações e seus eventos
            // são gravados juntos, ou nada é gravado.
            // O AuditableEntityInterceptor preenche CreatedAt/ModifiedAt durante esta chamada, e
            // as falhas transitórias do SQL são repetidas pelo EnableRetryOnFailure (veja AddPersistence).
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sqlException
                                           && SqlServerErrors.IsUniqueViolation(sqlException))
        {
            // 2601/2627: um índice ou constraint única rejeitou a linha (por exemplo, um email
            // duplicado salvo por uma requisição concorrente). A Application não enxerga o EF nem o
            // SqlClient, então recebe sua própria exceção e a transforma num erro esperado (409).
            // Qualquer outra coisa segue sem mudança até o handler global de exceções.
            throw new UniqueConstraintViolationException(sqlException.Message, ex);
        }
    }

    private void AddDataModels(List<AggregateRoot> aggregates)
    {
        foreach (AggregateRoot aggregate in aggregates)
        {
            AuditableDataModel dataModel = DataModelMapper.ToDataModel(aggregate);
            context.Add(dataModel);
        }
    }

    private void CopyLoadedChanges(List<LoadedAggregate> loaded)
    {
        foreach (LoadedAggregate item in loaded)
        {
            AuditableDataModel current = DataModelMapper.ToDataModel(item.Aggregate);

            // O agregado não conhece a auditoria: sem isto, o SetValues
            // apagaria o CreatedAt gravado. O ModifiedAt/ModifiedBy novo
            // vem do AuditableEntityInterceptor, se a linha mudou.
            current.CopyAuditFrom(item.Original);

            EntityEntry entry = context.Entry(item.Original);
            entry.CurrentValues.SetValues(current);
        }
    }

    // Só os agregados que levantaram eventos geram linhas.
    private void AddDomainEventsToOutbox(List<AggregateRoot> aggregates)
    {
        // Lido uma vez, para todas as mensagens deste commit terem o mesmo horário.
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;

        List<IDomainEvent> domainEvents = [.. aggregates.SelectMany(aggregate => aggregate.GetDomainEvents())];

        foreach (IDomainEvent domainEvent in domainEvents)
        {
            // Gravado como (nome completo do tipo, JSON). É pelo nome do tipo que o OutboxProcessor
            // reencontra o tipo do evento, então renomear ou mover um evento quebra as mensagens pendentes.
            (string type, string content) = OutboxSerializer.Serialize(domainEvent);

            OutboxMessage message = new()
            {
                Type = type,
                Content = content,
                OccurredAt = now,
                // Pronta imediatamente; depois de uma falha, o OutboxProcessor a adia (backoff).
                NextAttemptAt = now
            };

            context.OutboxMessages.Add(message);
        }

        // Limpos antes de salvar, para um segundo SaveChangesAsync não adicionar os mesmos eventos de novo.
        // Se esta gravação falhar, os eventos somem dos agregados, mas a requisição falha
        // junto. A AdoUnitOfWork só os limpa depois de um commit bem-sucedido.
        aggregates.ForEach(aggregate => aggregate.ClearDomainEvents());
    }
}
