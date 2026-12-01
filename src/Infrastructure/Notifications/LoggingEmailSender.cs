using CqrsApiExample.Application.Common.Interfaces.Notifications;
using Microsoft.Extensions.Logging;

namespace CqrsApiExample.Infrastructure.Notifications;

/// <summary>
///     Substituto que só loga o email (sem o destinatário, que é dado
///     pessoal). Troque-o por uma implementação com SMTP ou com um provedor
///     de email; nada mais precisa mudar.
/// </summary>
internal sealed class LoggingEmailSender(ILogger<LoggingEmailSender> logger) : IEmailSender
{
    public Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken)
    {
        logger.LogInformation("Email \"{Subject}\" enviado ({BodyLength} caracteres)", subject, body.Length);
        return Task.CompletedTask;
    }
}
