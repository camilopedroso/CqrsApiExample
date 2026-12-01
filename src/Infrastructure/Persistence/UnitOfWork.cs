using CqrsApiExample.Application.Common.Exceptions;
using CqrsApiExample.Application.Common.Interfaces.Persistence;
using CqrsApiExample.Domain.Common.Models;
using CqrsApiExample.Infrastructure.Outbox;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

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
///     Scoped como o <see cref="ApplicationDbContext"/> que ela compartilha com os repositórios,
///     então confirma tudo o que eles rastrearam durante a requisição. Os handlers de comando a
///     chamam explicitamente; os repositórios nunca salvam.
/// </remarks>
internal sealed class UnitOfWork(ApplicationDbContext context, TimeProvider timeProvider) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        // Transforma os eventos pendentes em linhas OutboxMessage rastreadas antes de salvar,
        // para o mesmo SaveChanges inseri-las junto com os agregados.
        AddDomainEventsToOutbox();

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

    private void AddDomainEventsToOutbox()
    {
        // Todo agregado rastreado: adicionado, alterado ou só carregado. Só os que
        // levantaram eventos geram linhas.
        List<AggregateRoot> aggregates = [.. context.ChangeTracker.Entries<AggregateRoot>()
                                                                  .Select(entry => entry.Entity)];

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
