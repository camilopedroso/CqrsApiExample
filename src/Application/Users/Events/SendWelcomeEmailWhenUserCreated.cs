using CqrsApiExample.Application.Common.Events;
using CqrsApiExample.Application.Common.Interfaces.Notifications;
using CqrsApiExample.Domain.UserAggregate.Events;

namespace CqrsApiExample.Application.Users.Events;

/// <summary>Envia um email de boas-vindas a um usuário que acabou de ser criado.</summary>
/// <remarks>
///     <para>
///         Nomeado como <c>&lt;Ação&gt;When&lt;Evento&gt;</c>, para que a pasta se leia como uma lista de reações.
///         É encontrado por varredura do assembly; nada o registra à mão.
///     </para>
///     <para>
///         Roda a partir do outbox, não do <c>CreateUserCommandHandler</c>: <c>User.Create</c> levanta
///         <see cref="UserCreatedDomainEvent" />, a unit of work o grava com o usuário na mesma
///         transação, e o background service do outbox chama este handler depois. Assim o
///         email só sai para um usuário que foi de fato salvo, a resposta HTTP não espera por
///         ele, e um envio que falhou é repetido com backoff em vez de fazer o request falhar.
///     </para>
///     <para>
///         A entrega é at-least-once: se o processo parar depois do envio, mas antes de o outbox
///         registrar este handler como concluído, o usuário recebe o email duas vezes. Isso é aceitável
///         para um email de boas-vindas; um handler cujo efeito colateral não possa se repetir
///         precisaria da sua própria checagem.
///     </para>
///     <para>
///         O nome completo do tipo é a sua identidade no outbox, então renomear ou mover a classe faz
///         as tentativas pendentes o rodarem de novo.
///     </para>
/// </remarks>
public sealed class SendWelcomeEmailWhenUserCreated(IEmailSender emailSender) :
    IDomainEventHandler<UserCreatedDomainEvent>
{
    public Task Handle(UserCreatedDomainEvent domainEvent, CancellationToken cancellationToken)
    {
        // Tudo vem do evento, que leva os dados de que o handler precisa: nenhuma query para
        // carregar o usuário. Os valores são os do momento em que o usuário foi criado, mesmo que o
        // usuário tenha mudado antes de o outbox chegar a esta mensagem.
        string subject = "Boas-vindas!";
        string body = $"Olá, {domainEvent.Name}! Sua conta foi criada.";

        // Sem try/catch: se o envio lançar exceção, o outbox a loga e agenda uma nova tentativa.
        // A Task é devolvida, não aguardada com await, porque não há nada a fazer depois dela.
        return emailSender.SendAsync(
            domainEvent.Email,
            subject,
            body,
            cancellationToken);
    }
}
