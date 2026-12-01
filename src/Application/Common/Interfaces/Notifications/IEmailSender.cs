namespace CqrsApiExample.Application.Common.Interfaces.Notifications;

/// <summary>
///     Envia um email. A Application depende só desta abstração; como o email
///     sai do sistema (SMTP, a API de um provedor de email...) é um detalhe da Infrastructure.
/// </summary>
/// <remarks>
///     <para>
///         Hoje é implementada pelo <c>LoggingEmailSender</c> (Infrastructure), um substituto que
///         só loga o assunto e o tamanho do corpo. Uma implementação real o substitui em
///         <c>AddInfrastructure</c>, e nada muda na Application. Os testes de integração
///         o trocam por um <c>FakeEmailSender</c> que registra o que foi enviado.
///     </para>
///     <para>
///         É chamada por handlers de eventos de domínio (<c>SendWelcomeEmailWhenUserCreated</c>), que
///         rodam a partir do outbox, nunca por um request handler: o email só sai depois que a
///         mudança foi gravada, e uma falha é repetida em vez de fazer o request HTTP falhar.
///         Como o outbox entrega pelo menos uma vez, o mesmo email pode ser enviado duas vezes.
///     </para>
///     <para>
///         Uma implementação deve lançar exceção quando o envio falhar, para que o outbox o repita, e
///         não deve logar o destinatário, que é um dado pessoal.
///     </para>
/// </remarks>
public interface IEmailSender
{
    /// <summary>Envia um email.</summary>
    /// <param name="to">O endereço do destinatário. Dado pessoal: não o logue.</param>
    /// <param name="subject">A linha de assunto.</param>
    /// <param name="body">O corpo da mensagem.</param>
    /// <param name="cancellationToken">Cancelado quando a aplicação está sendo encerrada.</param>
    Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken);
}
