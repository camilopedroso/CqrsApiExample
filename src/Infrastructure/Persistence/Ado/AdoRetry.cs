namespace CqrsApiExample.Infrastructure.Persistence.Ado;

/// <summary>
///     O equivalente ADO.NET do <c>EnableRetryOnFailure</c> do EF Core (veja
///     <c>AddPersistence</c>), com os mesmos limites: até 3 retentativas em
///     falhas transitórias, no máximo 5 s entre elas. A unidade inteira (conexão,
///     transação, comandos) é repetida, nunca um único comando dentro de uma
///     transação. Sem ele, a comparação entre os providers não seria
///     justa.
/// </summary>
internal static class AdoRetry
{
    private const int MaxRetries = 3;
    private static readonly TimeSpan BaseDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(5);

    public static async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation,
                                                CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await operation(cancellationToken);
            }
            catch (Exception ex) when (attempt < MaxRetries
                                       && !cancellationToken.IsCancellationRequested
                                       && SqlServerErrors.IsTransient(ex))
            {
                await Task.Delay(DelayFor(attempt), cancellationToken);
            }
        }
    }

    public static Task ExecuteAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken) =>
        ExecuteAsync(async token =>
        {
            await operation(token);
            return true;
        }, cancellationToken);

    // 1 s, 2 s, 4 s, ... com teto de 5 s.
    private static TimeSpan DelayFor(int attempt) =>
        TimeSpan.FromTicks(Math.Min(BaseDelay.Ticks << attempt, MaxDelay.Ticks));
}
