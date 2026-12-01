using System.Collections.Concurrent;
using System.Reflection;
using CqrsApiExample.Domain.Common.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CqrsApiExample.Application.Common.Events;

/// <summary>
///     Encontra os handlers de um evento de domínio e envolve cada um numa
///     <see cref="DomainEventHandlerInvocation" />, sem executá-los.
/// </summary>
/// <remarks>
///     <para>
///         Quem chama é o <c>OutboxProcessor</c> (Infrastructure). Ele roda cada invocação
///         separadamente e registra as que terminaram em <c>OutboxMessageConsumers</c> pelo
///         <see cref="DomainEventHandlerInvocation.HandlerName" />, então uma nova tentativa só roda
///         de novo os handlers que falharam. É por isso que esta classe entrega invocações em vez
///         de chamar cada handler ela mesma.
///     </para>
///     <para>
///         O outbox desserializa um evento como <see cref="IDomainEvent" />, mas os handlers são
///         registrados como <c>IDomainEventHandler&lt;TEvent&gt;</c> do tipo concreto
///         (por exemplo <c>UserCreatedDomainEvent</c>), que só é conhecido em tempo de execução.
///         <see cref="GetInvocations" /> liga os dois com reflection: fecha o método genérico
///         <see cref="CreateInvocations{TDomainEvent}" /> com o tipo do evento em tempo de execução,
///         e dali em diante o código volta a ser fortemente tipado.
///     </para>
///     <para>
///         Registrado como scoped, então os handlers vêm do escopo do outbox, com as suas próprias
///         dependências scoped.
///     </para>
/// </remarks>
public sealed class DomainEventDispatcher(IServiceProvider serviceProvider) : IDomainEventDispatcher
{
    // O método genérico aberto CreateInvocations<TDomainEvent>, buscado uma vez para a aplicação toda.
    // Ele é privado e de instância, daí os binding flags.
    private static readonly MethodInfo CreateInvocationsDefinition =
        typeof(DomainEventDispatcher).GetMethod(
            nameof(CreateInvocations),
            BindingFlags.NonPublic | BindingFlags.Instance)!;

    // Um método fechado por tipo de evento (CreateInvocations<UserCreatedDomainEvent>, ...).
    // O MakeGenericMethod é lento, e o outbox consulta o banco o tempo todo, então o resultado fica em cache.
    // Estático, para sobreviver ao escopo que o outbox cria a cada iteração, e concorrente
    // porque vários escopos podem usá-lo ao mesmo tempo.
    private static readonly ConcurrentDictionary<Type, MethodInfo> CreateInvocationsByEventType = new();

    public IReadOnlyList<DomainEventHandlerInvocation> GetInvocations(IDomainEvent domainEvent)
    {
        // O tipo em tempo de execução, por exemplo UserCreatedDomainEvent, e não o IDomainEvent do parâmetro.
        Type eventType = domainEvent.GetType();

        // O tipo do evento em tempo de execução escolhe os handlers, então o método genérico é fechado com ele uma vez por tipo.
        MethodInfo createInvocations = CreateInvocationsByEventType.GetOrAdd(
            eventType,
            type => CreateInvocationsDefinition.MakeGenericMethod(type));

        // Chama CreateInvocations<TEvent>(domainEvent) nesta instância. O Invoke só resolve os
        // handlers e monta os delegates; nenhum handler roda aqui, então a exceção de um handler é
        // lançada depois, pelo InvokeAsync, sem embrulho, e nunca como TargetInvocationException.
        object? invocations = createInvocations.Invoke(this, [domainEvent]);

        return (IReadOnlyList<DomainEventHandlerInvocation>)invocations!;
    }

    // Fortemente tipado daqui em diante: TDomainEvent é o tipo concreto do evento.
    private List<DomainEventHandlerInvocation> CreateInvocations<TDomainEvent>(TDomainEvent domainEvent)
        where TDomainEvent : IDomainEvent
    {
        // Todo handler registrado para este evento (varredura do assembly em AddDomainEventHandlers).
        // Um evento pode ter nenhum, um ou vários; nenhum significa uma lista vazia, não um erro.
        List<IDomainEventHandler<TDomainEvent>> handlers =
            [.. serviceProvider.GetServices<IDomainEventHandler<TDomainEvent>>()];

        List<DomainEventHandlerInvocation> invocations = [];

        foreach (IDomainEventHandler<TDomainEvent> handler in handlers)
        {
            DomainEventHandlerInvocation invocation = CreateInvocation(handler);
            invocations.Add(invocation);
        }

        return invocations;

        // Junta o nome do handler com um delegate que o executa. O delegate captura o handler
        // e o evento, para que quem chama possa executá-lo depois sem conhecer TDomainEvent.
        DomainEventHandlerInvocation CreateInvocation(IDomainEventHandler<TDomainEvent> handler)
        {
            // O nome completo do tipo é a identidade do handler em OutboxMessageConsumers: renomear ou
            // mover um handler faz as tentativas pendentes o rodarem de novo.
            string handlerName = handler.GetType().FullName!;

            DomainEventHandlerInvocation invocation = new(
                handlerName,
                cancellationToken => handler.Handle(domainEvent, cancellationToken));

            return invocation;
        }
    }
}
