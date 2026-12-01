namespace CqrsApiExample.Api.IntegrationTests;

/// <summary>
///     Para efeitos que acontecem em segundo plano (o outbox): repete uma
///     asserção até ela passar ou o tempo limite acabar.
/// </summary>
internal static class Eventually
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(50);

    public static async Task AssertAsync(Action assertion, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? DefaultTimeout);
        while (true)
        {
            try
            {
                assertion();
                return;
            }
            catch when (DateTime.UtcNow < deadline)
            {
                await Task.Delay(Interval);
            }
        }
    }

    /// <summary>
    ///     Confere que algo continua verdadeiro por um tempo, por exemplo, que nenhum segundo
    ///     email chega depois do primeiro.
    /// </summary>
    public static async Task StaysTrueAsync(Action assertion, TimeSpan? duration = null)
    {
        var until = DateTime.UtcNow + (duration ?? TimeSpan.FromSeconds(1));
        while (DateTime.UtcNow < until)
        {
            assertion();
            await Task.Delay(Interval);
        }
    }
}
