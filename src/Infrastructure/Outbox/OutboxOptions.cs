namespace CqrsApiExample.Infrastructure.Outbox;

public sealed class OutboxOptions
{
    /// <summary>Espera entre as consultas quando não havia nada (ou menos que um lote cheio) para processar.</summary>
    public TimeSpan PollingInterval { get; set; } = TimeSpan.FromSeconds(2);

    public int BatchSize { get; set; } = 20;

    /// <summary>Depois de tantas falhas, a mensagem fica parada com o seu erro (dead letter).</summary>
    public int MaxAttempts { get; set; } = 10;

    /// <summary>Espera depois da primeira falha; ela dobra a cada nova falha, até <see cref="MaxRetryDelay"/>.</summary>
    public TimeSpan BaseRetryDelay { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    ///     Por quanto tempo uma mensagem reservada fica com um processor. Se o
    ///     processo morrer, outro pega a mensagem depois desse tempo.
    /// </summary>
    public TimeSpan LockDuration { get; set; } = TimeSpan.FromMinutes(1);
}
