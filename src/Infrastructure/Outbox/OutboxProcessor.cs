using CqrsApiExample.Application.Common.Events;
using CqrsApiExample.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CqrsApiExample.Infrastructure.Outbox;

/// <summary>
///     Trata um lote de mensagens pendentes do outbox: reserva as mensagens, roda cada
///     handler que ainda não tratou cada uma delas e agenda uma nova tentativa com
///     backoff exponencial quando algo falha. A entrega é at-least-once (pelo menos uma vez).
/// </summary>
internal sealed class OutboxProcessor(ApplicationDbContext context,
                                      IDomainEventDispatcher dispatcher,
                                      TimeProvider timeProvider,
                                      IOptions<OutboxOptions> options,
                                      ILogger<OutboxProcessor> logger)
{
    private readonly OutboxOptions _options = options.Value;

    /// <returns>Quantas mensagens foram reservadas.</returns>
    public async Task<int> ProcessBatchAsync(CancellationToken cancellationToken)
    {
        var messages = await ClaimBatchAsync(cancellationToken);

        foreach (var message in messages)
        {
            await ProcessAsync(message, cancellationToken);
        }

        return messages.Count;
    }

    /// <summary>
    ///     Reserva (lease) as mensagens vencidas num único comando. O READPAST pula as linhas
    ///     que outro processor está reservando neste momento, então as instâncias nunca dividem
    ///     uma mensagem e nenhuma transação fica aberta enquanto os handlers rodam. O nome da
    ///     tabela é escrito com o schema (<see cref="Schemas.Messaging" />) porque um valor
    ///     interpolado viraria um parâmetro, não um identificador.
    /// </summary>
    private Task<List<OutboxMessage>> ClaimBatchAsync(CancellationToken cancellationToken)
    {
        var now = Now();
        var lockedUntil = now + _options.LockDuration;

        return context.OutboxMessages
                      .FromSql($"""
                                WITH due AS (
                                    SELECT TOP ({_options.BatchSize}) *
                                    FROM [Messaging].[OutboxMessages] WITH (ROWLOCK, UPDLOCK, READPAST)
                                    WHERE ProcessedAt IS NULL
                                      AND Attempts < {_options.MaxAttempts}
                                      AND NextAttemptAt <= {now}
                                      AND (LockedUntil IS NULL OR LockedUntil < {now})
                                    ORDER BY OccurredAt)
                                UPDATE due SET LockedUntil = {lockedUntil}
                                OUTPUT INSERTED.*
                                """)
                      .ToListAsync(cancellationToken);
    }

    private async Task ProcessAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        try
        {
            var domainEvent = OutboxSerializer.Deserialize(message.Type, message.Content);
            var completedHandlers = await context.OutboxMessageConsumers
                                                 .Where(consumer => consumer.MessageId == message.Id)
                                                 .Select(consumer => consumer.HandlerName)
                                                 .ToListAsync(cancellationToken);

            foreach (var invocation in dispatcher.GetInvocations(domainEvent))
            {
                if (completedHandlers.Contains(invocation.HandlerName))
                {
                    continue;
                }

                await invocation.InvokeAsync(cancellationToken);

                // Gravado na hora, para uma falha num handler seguinte não fazer este rodar de novo.
                context.OutboxMessageConsumers.Add(new OutboxMessageConsumer(message.Id, invocation.HandlerName, Now()));
                await context.SaveChangesAsync(cancellationToken);
            }

            message.ProcessedAt = Now();
            message.Error = null;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            ScheduleRetry(message, ex);
        }

        // No desligamento, a mensagem não é alterada: o lease expira e ela é pega de novo.
        message.LockedUntil = null;
        await context.SaveChangesAsync(cancellationToken);
    }

    private void ScheduleRetry(OutboxMessage message, Exception exception)
    {
        message.Attempts++;
        message.Error = exception.ToString();

        var delay = TimeSpan.FromTicks(Math.Min(_options.BaseRetryDelay.Ticks * (1L << Math.Min(message.Attempts - 1, 30)),
                                                _options.MaxRetryDelay.Ticks));
        message.NextAttemptAt = Now() + delay;

        if (message.Attempts >= _options.MaxAttempts)
        {
            logger.LogError(exception,
                            "A mensagem do outbox {MessageId} ({MessageType}) falhou {Attempts} vezes e não será tentada de novo",
                            message.Id, message.Type, message.Attempts);
        }
        else
        {
            logger.LogWarning(exception,
                              "A mensagem do outbox {MessageId} ({MessageType}) falhou (tentativa {Attempts}); próxima tentativa em {NextAttemptAt:O}",
                              message.Id, message.Type, message.Attempts, message.NextAttemptAt);
        }
    }

    private DateTime Now() => timeProvider.GetUtcNow().UtcDateTime;
}
