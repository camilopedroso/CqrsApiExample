using System.Threading.RateLimiting;

namespace CqrsApiExample.Api.Common.Security;

/// <summary>
///     The <c>RateLimiting</c> configuration section: how many requests a client may make, overall and on
///     the endpoints that are worth guessing at (login and registration).
/// </summary>
/// <remarks>
///     A client is the signed-in user (the token's <c>sub</c>) when there is one, otherwise its IP
///     address. Behind a reverse proxy every request would come from the proxy's address, so
///     forwarded headers must be configured first (<c>UseForwardedHeaders</c>); this example has no proxy.
/// </remarks>
public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    /// <summary>
    ///     Every request, per client: generous, it only stops runaway clients. A burst of 300, then 5 a
    ///     second (300 a minute on average).
    /// </summary>
    public TokenBucketSettings Global { get; set; } = new()
    {
        TokenLimit = 300,
        TokensPerPeriod = 5,
        ReplenishmentPeriod = TimeSpan.FromSeconds(1)
    };

    /// <summary>
    ///     Login and registration, per IP address: strict, because each attempt runs the slow password
    ///     hasher and a burst of them is how passwords get guessed. A burst of 10, then one every 6
    ///     seconds (10 a minute on average).
    /// </summary>
    public TokenBucketSettings Authentication { get; set; } = new()
    {
        TokenLimit = 10,
        TokensPerPeriod = 1,
        ReplenishmentPeriod = TimeSpan.FromSeconds(6)
    };

    /// <summary>
    ///     A bucket of at most <see cref="TokenLimit"/> tokens, refilled with <see cref="TokensPerPeriod"/>
    ///     every <see cref="ReplenishmentPeriod"/>. Each request takes one; an empty bucket gets 429.
    /// </summary>
    /// <remarks>
    ///     A token bucket, not a fixed window: a fixed window resets all at once, so a client could spend
    ///     its whole limit at the end of one window and again at the start of the next (twice the limit
    ///     in a few seconds). An emptied bucket only refills at its steady rate, so after one burst the
    ///     client is held to that rate. Unlike the sliding window limiter, it also knows when the next
    ///     token arrives, which is what <c>Retry-After</c> needs.
    /// </remarks>
    public sealed class TokenBucketSettings
    {
        /// <summary>The bucket's size: the largest burst a client can make.</summary>
        public int TokenLimit { get; set; }

        /// <summary>Tokens added each <see cref="ReplenishmentPeriod"/>: the steady rate.</summary>
        public int TokensPerPeriod { get; set; }

        public TimeSpan ReplenishmentPeriod { get; set; }

        /// <summary>
        ///     The limiter's own options. No queue: a request over the limit is refused at once (with
        ///     <c>Retry-After</c>) instead of being held open, which would cost the server more.
        /// </summary>
        public TokenBucketRateLimiterOptions ToLimiterOptions()
        {
            TokenBucketRateLimiterOptions options = new()
            {
                TokenLimit = TokenLimit,
                TokensPerPeriod = TokensPerPeriod,
                ReplenishmentPeriod = ReplenishmentPeriod,
                QueueLimit = 0,
                AutoReplenishment = true
            };

            return options;
        }
    }
}
