using CqrsApiExample.Domain.Common.Models;

namespace CqrsApiExample.Application.Common.Events;

/// <summary>
///     Reage a um evento de domínio depois que as mudanças que o levantaram foram salvas.
///     Roda a partir do outbox, então pode rodar mais de uma vez se o processo parar
///     logo depois dele: os efeitos colaterais devem tolerar isso. As implementações são
///     registradas por varredura do assembly em <c>AddApplication</c>.
/// </summary>
/// <remarks>
///     <para>
///         Para reagir a um evento, acrescente ao projeto Application uma classe que implemente esta
///         interface para o evento concreto, por exemplo
///         <c>SendWelcomeEmailWhenUserCreated : IDomainEventHandler&lt;UserCreatedDomainEvent&gt;</c>.
///         Não é preciso registrar mais nada, e um evento pode ter vários handlers.
///     </para>
///     <para>
///         Cada handler é acompanhado separadamente pelo nome completo do seu tipo
///         (<see cref="DomainEventHandlerInvocation.HandlerName" />): quando termina, o outbox o
///         registra e nunca mais o roda para aquela mensagem. Quando lança exceção, o outbox para de
///         processar aquela mensagem, loga a exceção e agenda uma nova tentativa com backoff
///         exponencial; a nova tentativa pula os handlers já registrados, então roda este e os que
///         ainda não tinham rodado. Por isso, um handler deve simplesmente lançar a exceção ao falhar,
///         sem capturar nem logar. Renomeá-lo ou movê-lo faz as tentativas pendentes o rodarem de novo.
///     </para>
///     <para>
///         O <c>in</c> torna a interface contravariante, mas o container resolve os handlers pelo tipo
///         fechado exato (<c>IDomainEventHandler&lt;UserCreatedDomainEvent&gt;</c>), então um
///         handler escrito para um tipo base ou para o próprio <see cref="IDomainEvent" /> não é chamado.
///     </para>
/// </remarks>
/// <typeparam name="TDomainEvent">O tipo concreto do evento a que o handler reage.</typeparam>
public interface IDomainEventHandler<in TDomainEvent> where TDomainEvent : IDomainEvent
{
    /// <summary>Trata um evento. Roda no escopo de background do outbox, não num request HTTP.</summary>
    /// <param name="domainEvent">O evento, como foi desserializado da sua linha no outbox.</param>
    /// <param name="cancellationToken">Cancelado quando a aplicação está sendo encerrada.</param>
    Task Handle(TDomainEvent domainEvent, CancellationToken cancellationToken);
}
