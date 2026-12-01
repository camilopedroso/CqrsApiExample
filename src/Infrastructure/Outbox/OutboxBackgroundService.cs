using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CqrsApiExample.Infrastructure.Outbox;

/// <summary>Roda o <see cref="OutboxProcessor"/> em loop enquanto a aplicação estiver rodando.</summary>
internal sealed class OutboxBackgroundService(IServiceScopeFactory scopeFactory,
                                              IOptions<OutboxOptions> options,
                                              TimeProvider timeProvider,
                                              ILogger<OutboxBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var outboxOptions = options.Value;

        while (!stoppingToken.IsCancellationRequested)
        {
            var claimed = 0;
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var processor = scope.ServiceProvider.GetRequiredService<OutboxProcessor>();
                claimed = await processor.ProcessBatchAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Por exemplo, o banco está fora. Mantém o loop vivo e tenta de novo mais tarde.
                logger.LogError(ex, "O processamento do outbox falhou; nova tentativa em {PollingInterval}", outboxOptions.PollingInterval);
            }

            // Um lote cheio indica que pode haver mais mensagens esperando, então roda de novo na hora.
            if (claimed < outboxOptions.BatchSize)
            {
                try
                {
                    await Task.Delay(outboxOptions.PollingInterval, timeProvider, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }
}
