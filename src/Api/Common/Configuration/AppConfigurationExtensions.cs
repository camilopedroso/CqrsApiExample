using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.Configuration.AzureAppConfiguration;
using Microsoft.Extensions.Configuration.AzureAppConfiguration.FeatureManagement;

namespace CqrsApiExample.Api.Common.Configuration;

/// <summary>
///     Lê configuração e feature flags do Azure App Configuration, quando
///     <c>AppConfiguration:Endpoint</c> está definido.
/// </summary>
/// <remarks>
///     <para>
///         Por quê: mudar um valor (ou ligar uma feature flag) sem deploy e
///         sem reiniciar a API, num lugar só para várias instâncias.
///     </para>
///     <para>
///         Sem senha: a conexão usa a identidade gerenciada (o
///         <see cref="DefaultAzureCredential"/>), que precisa do papel
///         <c>App Configuration Data Reader</c> na store.
///     </para>
///     <para>
///         Precedência: adicionado por último, vence o
///         <c>appsettings.json</c> e as variáveis de ambiente. Uma chave que
///         não está na store continua vindo de onde vinha.
///     </para>
///     <para>
///         Onde é usado: <c>Program.cs</c>. Sem o endpoint (máquina local,
///         testes) os dois métodos não fazem nada.
///     </para>
/// </remarks>
public static class AppConfigurationExtensions
{
    /// <summary>
    ///     A URL da store, por exemplo https://appcs-x.azconfig.io.
    /// </summary>
    public const string EndpointKey = "AppConfiguration:Endpoint";

    /// <summary>
    ///     De quanto em quanto tempo, no máximo, a API pergunta à store se algo
    ///     mudou. Um valor menor deixa a mudança mais rápida e gasta mais
    ///     requisições da cota da store.
    /// </summary>
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(30);

    public static WebApplicationBuilder AddAppConfigurationIfConfigured(
        this WebApplicationBuilder builder)
    {
        string? endpoint = builder.Configuration[EndpointKey];

        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return builder;
        }

        Uri endpointUri = new(endpoint);
        TokenCredential credential = new DefaultAzureCredential();

        builder.Configuration.AddAzureAppConfiguration(ConfigureStore);

        // O refresher que o middleware UseAzureAppConfiguration usa.
        builder.Services.AddAzureAppConfiguration();

        return builder;

        void ConfigureStore(AzureAppConfigurationOptions options)
        {
            options.Connect(endpointUri, credential);

            // As chaves sem label (as feature flags têm uma seleção própria).
            options.Select(KeyFilter.Any, LabelFilter.Null);

            // Relê tudo quando qualquer chave selecionada muda.
            options.ConfigureRefresh(ConfigureRefresh);

            // Seção FeatureManagement, a mesma que o appsettings.json usa.
            options.UseFeatureFlags(ConfigureFeatureFlags);
        }

        static void ConfigureRefresh(
            AzureAppConfigurationRefreshOptions refresh)
        {
            refresh.RegisterAll();
            refresh.SetRefreshInterval(RefreshInterval);
        }

        static void ConfigureFeatureFlags(FeatureFlagOptions featureFlags)
        {
            featureFlags.SetRefreshInterval(RefreshInterval);
        }
    }

    /// <summary>
    ///     Liga o middleware que, a cada requisição, dispara (sem esperar) a
    ///     verificação da store, respeitando o intervalo acima.
    /// </summary>
    /// <remarks>
    ///     O que acontece se não chegar nenhuma requisição: nada é relido. O
    ///     outbox (que roda em segundo plano) vê a mudança depois da próxima
    ///     requisição que passar do intervalo.
    /// </remarks>
    public static WebApplication UseAppConfigurationIfConfigured(
        this WebApplication app)
    {
        string? endpoint = app.Configuration[EndpointKey];

        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return app;
        }

        app.UseAzureAppConfiguration();

        return app;
    }
}
