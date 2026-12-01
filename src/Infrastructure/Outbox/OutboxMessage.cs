namespace CqrsApiExample.Infrastructure.Outbox;

/// <summary>
///     Um evento de domínio esperando para ser tratado. Ele é gravado na mesma transação
///     da alteração que o levantou, então existe se, e somente se, essa alteração foi
///     confirmada.
/// </summary>
internal sealed class OutboxMessage
{
    public Guid Id { get; private init; } = Guid.CreateVersion7();

    /// <summary>Nome completo do tipo do evento de domínio (veja <see cref="OutboxSerializer"/>).</summary>
    public required string Type { get; init; }

    /// <summary>O evento de domínio em JSON.</summary>
    public required string Content { get; init; }

    public DateTime OccurredAt { get; init; }

    /// <summary>Não é pega antes deste momento (backoff depois de uma falha).</summary>
    public DateTime NextAttemptAt { get; set; }

    /// <summary>Lease: um processor é dono da mensagem até este momento.</summary>
    public DateTime? LockedUntil { get; set; }

    public DateTime? ProcessedAt { get; set; }

    public int Attempts { get; set; }

    /// <summary>A última falha, guardada para diagnóstico.</summary>
    public string? Error { get; set; }
}

/// <summary>Registra que um handler concluiu uma mensagem, para uma nova tentativa nunca rodá-lo de novo.</summary>
internal sealed record OutboxMessageConsumer(Guid MessageId, string HandlerName, DateTime ProcessedAt);
