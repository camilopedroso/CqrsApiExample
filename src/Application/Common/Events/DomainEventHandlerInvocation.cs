namespace CqrsApiExample.Application.Common.Events;

/// <summary>Um único handler pronto para tratar um evento de domínio.</summary>
/// <remarks>
///     O handler e o evento já estão capturados em <see cref="InvokeAsync" />, então quem chama
///     (o outbox) pode executá-lo sem conhecer o tipo concreto do evento.
///     <see cref="IDomainEventDispatcher.GetInvocations" /> cria uma por handler.
/// </remarks>
/// <param name="HandlerName">
///     Nome estável do handler (o nome completo do seu tipo), usado para lembrar que ele já rodou.
///     O outbox o grava em <c>OutboxMessageConsumers</c> e o pula numa nova tentativa.
/// </param>
/// <param name="InvokeAsync">Executa o handler para o evento.</param>
public sealed record DomainEventHandlerInvocation(
    string HandlerName,
    Func<CancellationToken, Task> InvokeAsync);
