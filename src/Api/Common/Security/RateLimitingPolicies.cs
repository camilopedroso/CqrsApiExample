namespace CqrsApiExample.Api.Common.Security;

/// <summary>
///     Os nomes das políticas de rate limiting, para o <c>[EnableRateLimiting(...)]</c>.
/// </summary>
public static class RateLimitingPolicies
{
    /// <summary>
    ///     Login e cadastro: <see cref="RateLimitingOptions.Authentication"/>, por endereço IP.
    /// </summary>
    public const string Authentication = "authentication";
}
