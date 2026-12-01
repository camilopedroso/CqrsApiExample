using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace CqrsApiExample.Api.Common.Security;

/// <summary>
///     O que um cliente acima do limite recebe: 429 e quando tentar de novo.</summary>
/// <remarks>
///     O corpo fica vazio de propósito: o <c>UseStatusCodePages</c> transforma o 429 vazio num
///     ProblemDetails com <c>Request.TooManyRequests</c>, como todos os outros erros do framework.
/// </remarks>
internal static class RateLimitRejection
{
    public static ValueTask OnRejectedAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        // O limiter de token bucket sabe quando chega o próximo token; o Retry-After vai em segundos inteiros.
        bool hasRetryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan retryAfter);

        if (hasRetryAfter)
        {
            int seconds = (int)Math.Ceiling(retryAfter.TotalSeconds);
            context.HttpContext.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        }

        return ValueTask.CompletedTask;
    }
}
