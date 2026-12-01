using System.Threading.RateLimiting;

namespace CqrsApiExample.Api.Common.Security;

/// <summary>
///     A seção de configuração <c>RateLimiting</c>: quantas requisições um cliente pode fazer, no geral e
///     nos endpoints em que vale a pena tentar adivinhar (login e cadastro).
/// </summary>
/// <remarks>
///     Um cliente é o usuário autenticado (o <c>sub</c> do token) quando há um, senão o seu endereço
///     IP. Atrás de um proxy reverso, toda requisição viria do endereço do proxy, então os
///     forwarded headers precisam ser configurados antes (<c>UseForwardedHeaders</c>); este exemplo não tem proxy.
/// </remarks>
public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    /// <summary>
    ///     Toda requisição, por cliente: generoso, só segura clientes descontrolados. Uma rajada de 300, depois
    ///     5 por segundo (300 por minuto, em média).
    /// </summary>
    public TokenBucketSettings Global { get; set; } = new()
    {
        TokenLimit = 300,
        TokensPerPeriod = 5,
        ReplenishmentPeriod = TimeSpan.FromSeconds(1)
    };

    /// <summary>
    ///     Login e cadastro, por endereço IP: rígido, porque cada tentativa roda o hasher de senhas, que é
    ///     lento, e é em rajadas que senhas são adivinhadas. Uma rajada de 10, depois uma a cada 6
    ///     segundos (10 por minuto, em média).
    /// </summary>
    public TokenBucketSettings Authentication { get; set; } = new()
    {
        TokenLimit = 10,
        TokensPerPeriod = 1,
        ReplenishmentPeriod = TimeSpan.FromSeconds(6)
    };

    /// <summary>
    ///     Um bucket de no máximo <see cref="TokenLimit"/> tokens, reabastecido com <see cref="TokensPerPeriod"/>
    ///     a cada <see cref="ReplenishmentPeriod"/>. Cada requisição consome um; um bucket vazio recebe 429.
    /// </summary>
    /// <remarks>
    ///     Um token bucket, e não uma janela fixa: a janela fixa zera de uma vez, então um cliente poderia gastar
    ///     todo o limite no fim de uma janela e de novo no começo da seguinte (o dobro do limite em
    ///     poucos segundos). Um bucket esvaziado só reabastece no seu ritmo constante, então depois de uma rajada
    ///     o cliente fica preso a esse ritmo. Ao contrário do limiter de janela deslizante, ele também sabe quando
    ///     chega o próximo token, que é o que o <c>Retry-After</c> precisa.
    /// </remarks>
    public sealed class TokenBucketSettings
    {
        /// <summary>O tamanho do bucket: a maior rajada que um cliente pode fazer.</summary>
        public int TokenLimit { get; set; }

        /// <summary>Tokens adicionados a cada <see cref="ReplenishmentPeriod"/>: o ritmo constante.</summary>
        public int TokensPerPeriod { get; set; }

        public TimeSpan ReplenishmentPeriod { get; set; }

        /// <summary>
        ///     As opções do próprio limiter. Sem fila: uma requisição acima do limite é recusada na hora (com
        ///     <c>Retry-After</c>), em vez de ficar aberta esperando, o que custaria mais ao servidor.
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
