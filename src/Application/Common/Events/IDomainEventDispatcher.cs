using CqrsApiExample.Domain.Common.Models;

namespace CqrsApiExample.Application.Common.Events;

/// <summary>
///     Transforma um evento de domínio numa invocação por handler, sem executá-los.
/// </summary>
/// <remarks>
///     <para>
///         Definida na Application, ao lado de <see cref="IDomainEventHandler{TEvent}" />, e usada
///         pelo outbox na Infrastructure: o outbox sabe gravar, reservar e repetir
///         mensagens, mas não sabe quais handlers existem. A implementação é o
///         <see cref="DomainEventDispatcher" />.
///     </para>
///     <para>
///         De propósito, não é um publisher. Executar os handlers fica a cargo de quem chama, para que cada um
///         possa ter sucesso, falhar e ser repetido separadamente, e um handler que falha não faz os outros
///         rodarem de novo (a entrega é at-least-once por handler).
///     </para>
/// </remarks>
public interface IDomainEventDispatcher
{
    /// <summary>
    ///     Uma invocação por handler do evento, para que quem chama possa executar, acompanhar
    ///     e repetir cada handler separadamente.
    /// </summary>
    /// <param name="domainEvent">
    ///     O evento como o outbox o desserializou; o seu tipo em tempo de execução escolhe os handlers.
    /// </param>
    /// <returns>Uma lista vazia quando o evento não tem handlers.</returns>
    IReadOnlyList<DomainEventHandlerInvocation> GetInvocations(IDomainEvent domainEvent);
}
