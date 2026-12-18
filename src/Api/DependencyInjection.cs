using System.Security.Claims;
using System.Threading.RateLimiting;
using CqrsApiExample.Api.Common.Authentication;
using CqrsApiExample.Api.Common.Errors;
using CqrsApiExample.Api.Common.OpenApi;
using CqrsApiExample.Api.Common.Security;
using CqrsApiExample.Application.Common.Interfaces.Authentication;
using CqrsApiExample.Domain.Common.Results;
using CqrsApiExample.Infrastructure.Authentication;
using CqrsApiExample.Infrastructure.Persistence.Instrumentation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Net.Http.Headers;
using Microsoft.OpenTelemetry;
using OpenTelemetry;
using OpenTelemetry.Metrics;

namespace CqrsApiExample.Api;

/// <summary>
///     Registra a camada de apresentação (ASP.NET Core): os controllers, o formato de toda
///     resposta de erro (ProblemDetails com <c>errorCodes</c>) e o documento OpenAPI.
/// </summary>
/// <remarks>
///     Chamado primeiro no <c>Program.cs</c>:
///     <c>AddPresentation().AddApplication().AddInfrastructure().AddPersistence(config)</c>.
///     Os middlewares que usam estes serviços (<c>UseExceptionHandler</c>,
///     <c>UseStatusCodePages</c>, <c>MapOpenApi</c>) são configurados no <c>Program.cs</c>.
/// </remarks>
public static class DependencyInjection
{
    // Extensão do ProblemDetails que leva os códigos de erro em toda resposta de problema.
    private const string ErrorCodesKey = "errorCodes";

    // Chave de configuração das origens de navegador permitidas pelo CORS (um array).
    private const string AllowedOriginsKey = "Cors:AllowedOrigins";

    // A variável de ambiente que o App Service e a distro do OpenTelemetry
    // usam para a connection string do Application Insights.
    private const string ApplicationInsightsConnectionStringKey =
        "APPLICATIONINSIGHTS_CONNECTION_STRING";

    public static IServiceCollection AddPresentation(this IServiceCollection services)
    {
        AddControllers(services);
        AddErrorResponses(services);
        AddAuthentication(services);
        AddRateLimiting(services);
        AddCors(services);

        // O documento OpenAPI; o Program.cs o mapeia (/openapi/v1.json), e o Swagger UI em Development.
        // Os transformers descrevem o token bearer, para o Swagger UI mostrar um botão "Authorize".
        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer<BearerSecuritySchemeTransformer>();
            options.AddOperationTransformer<BearerSecurityRequirementTransformer>();
        });

        return services;
    }

    /// <summary>
    ///     Envia traces, métricas e logs ao Application Insights (Azure
    ///     Monitor) pelo OpenTelemetry, só quando há uma connection string
    ///     configurada.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Por quê: sem a connection string (máquina local, testes) nada
    ///         é registrado, então a API se comporta como antes, sem tentar
    ///         enviar telemetria a lugar nenhum.
    ///     </para>
    ///     <para>
    ///         O que é coletado: requisições do ASP.NET Core, chamadas ao SQL
    ///         Server (SqlClient, usado pelo EF Core e pelo ADO.NET), chamadas
    ///         HTTP de saída, os logs do <c>ILogger</c> e o meter
    ///         <see cref="PersistenceMeter.Name"/> (duração de cada operação de
    ///         persistência, por provider).
    ///     </para>
    ///     <para>
    ///         Onde configurar: a variável de ambiente
    ///         <c>APPLICATIONINSIGHTS_CONNECTION_STRING</c>, que o App Service
    ///         define ao ligar o Application Insights.
    ///     </para>
    /// </remarks>
    public static IServiceCollection AddObservability(
        this IServiceCollection services,
        IConfiguration configs)
    {
        string? connectionString =
            configs[ApplicationInsightsConnectionStringKey];

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return services;
        }

        // A distro só acompanha os meters que conhece (ASP.NET Core,
        // HttpClient); os da aplicação precisam ser assinados pelo nome.
        services.ConfigureOpenTelemetryMeterProvider(AddPersistenceMeter);

        IOpenTelemetryBuilder openTelemetry = services.AddOpenTelemetry();
        openTelemetry.UseMicrosoftOpenTelemetry(ConfigureDistro);

        return services;

        static void AddPersistenceMeter(MeterProviderBuilder metrics) =>
            metrics.AddMeter(PersistenceMeter.Name);

        // Exporters explícito: sem ele, a distro decide sozinha para onde
        // enviar; aqui o destino é sempre o Azure Monitor.
        void ConfigureDistro(MicrosoftOpenTelemetryOptions options)
        {
            options.Exporters = ExportTarget.AzureMonitor;
            options.AzureMonitor.ConnectionString = connectionString;
        }
    }

    /// <summary>
    ///     Requisições por cliente, em token buckets (<see cref="RateLimitingOptions"/>, seção <c>RateLimiting</c>):
    ///     um limite global generoso por usuário ou IP, e um rígido por IP no login e no cadastro
    ///     (<c>[EnableRateLimiting(RateLimitingPolicies.Authentication)]</c>). Acima do limite: 429 com
    ///     <c>Retry-After</c>, e um corpo ProblemDetails com <c>Request.TooManyRequests</c>.
    /// </summary>
    private static void AddRateLimiting(IServiceCollection services)
    {
        services.AddOptions<RateLimitingOptions>()
                .BindConfiguration(RateLimitingOptions.SectionName);

        services.AddRateLimiter(_ => { });

        // Configurado a partir de RateLimitingOptions no primeiro uso, para os testes poderem mudar os limites.
        services.AddOptions<RateLimiterOptions>()
                .Configure<IOptions<RateLimitingOptions>>(ConfigureRateLimiter);

        // Roda uma vez, quando o middleware de rate limiting é montado na inicialização, e não no registro:
        // a essa altura a configuração, incluindo o que os testes sobrescrevem, já é a final.
        static void ConfigureRateLimiter(
            RateLimiterOptions limiter,
            IOptions<RateLimitingOptions> rateLimitingOptions)
        {
            // Os limites da seção RateLimiting, convertidos aqui, uma vez, nas opções do próprio limiter,
            // para as funções de partição abaixo não os remontarem a cada requisição.
            RateLimitingOptions limits = rateLimitingOptions.Value;
            TokenBucketRateLimiterOptions globalLimit = limits.Global.ToLimiterOptions();
            TokenBucketRateLimiterOptions authenticationLimit = limits.Authentication.ToLimiterOptions();

            // Uma requisição recusada recebe 429 (o padrão é 503, que culparia o servidor), e o
            // OnRejected adiciona o Retry-After. O corpo fica vazio: o UseStatusCodePages o preenche.
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = RateLimitRejection.OnRejectedAsync;

            // O limiter global vê toda requisição, com política no endpoint ou não. "Particionado" quer dizer
            // um token bucket por chave (por usuário ou IP), então um cliente ocupado nunca gasta os tokens de outro.
            PartitionedRateLimiter<HttpContext> globalLimiter =
                PartitionedRateLimiter.Create<HttpContext, string>(GlobalPartition);
            limiter.GlobalLimiter = globalLimiter;

            // Uma política nomeada, aplicada só onde há [EnableRateLimiting(RateLimitingPolicies.Authentication)]
            // (login e cadastro). Ela soma ao limite global: uma requisição ali precisa de um token
            // dos dois buckets.
            limiter.AddPolicy(RateLimitingPolicies.Authentication, AuthenticationPartition);

            // Escolhe o bucket de uma requisição no limite global. O UseRateLimiter roda depois do
            // UseAuthentication, então aqui o context.User já tem as claims do token.
            RateLimitPartition<string> GlobalPartition(HttpContext context)
            {
                // Um usuário autenticado mantém um único bucket, de qualquer endereço que chame. Um
                // cliente anônimo só pode ser distinguido pelo endereço IP. Os prefixos impedem que os
                // dois tipos de chave colidam.
                string? userId = context.User.FindFirstValue(AccessTokenClaims.Subject);
                string address = ClientAddress(context);
                string key = userId is null ? $"ip:{address}" : $"user:{userId}";

                // A factory (_ => globalLimit) só roda na primeira vez que uma chave aparece; depois
                // o mesmo bucket é reaproveitado. Um bucket que encheu por completo está ocioso, e o
                // limiter particionado o descarta, então a memória acompanha só os clientes ativos.
                RateLimitPartition<string> partition =
                    RateLimitPartition.GetTokenBucketLimiter(key, _ => globalLimit);

                return partition;
            }

            // Escolhe o bucket de uma requisição de login ou cadastro: sempre pelo endereço IP, nunca
            // pelo usuário, porque quem tenta adivinhar senhas ainda não tem token.
            RateLimitPartition<string> AuthenticationPartition(HttpContext context)
            {
                string key = ClientAddress(context);

                RateLimitPartition<string> partition =
                    RateLimitPartition.GetTokenBucketLimiter(key, _ => authenticationLimit);

                return partition;
            }
        }

        // Sem endereço nos testes (TestServer): todas essas requisições dividem uma partição.
        static string ClientAddress(HttpContext context) =>
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }

    /// <summary>
    ///     Quais origens de navegador podem chamar a API (<c>Cors:AllowedOrigins</c>, um array; nenhuma por padrão).
    ///     Só o que um cliente precisa: GET e POST, os headers <c>Authorization</c> e <c>Content-Type</c>,
    ///     e a leitura de <c>Location</c> e <c>Retry-After</c>. Sem credenciais (cookies): o token vai
    ///     num header, então o navegador nunca o envia por conta própria.
    /// </summary>
    /// <remarks>
    ///     O CORS só diz aos navegadores o que eles podem ler; não protege nada contra outros clientes.
    ///     Sem origens configuradas, navegadores em outros sites simplesmente não conseguem chamar a API.
    /// </remarks>
    private static void AddCors(IServiceCollection services)
    {
        services.AddCors();

        services.AddOptions<CorsOptions>()
                .Configure<IConfiguration>(ConfigureCors);

        static void ConfigureCors(CorsOptions cors, IConfiguration configuration)
        {
            string[] allowedOrigins = configuration.GetSection(AllowedOriginsKey).Get<string[]>() ?? [];

            cors.AddDefaultPolicy(policy => policy.WithOrigins(allowedOrigins)
                                                  .WithMethods(HttpMethods.Get, HttpMethods.Post, HttpMethods.Put)
                                                  .WithHeaders(HeaderNames.Authorization, HeaderNames.ContentType)
                                                  .WithExposedHeaders(HeaderNames.Location, HeaderNames.RetryAfter)
                                                  .SetPreflightMaxAge(TimeSpan.FromMinutes(10)));
        }
    }

    /// <summary>
    ///     Tokens JWT bearer, validados com as mesmas configurações <c>Jwt</c> com que a Infrastructure
    ///     os emite, e uma política fallback que faz todo endpoint exigir um token válido, a menos que
    ///     diga <c>[AllowAnonymous]</c>: um endpoint novo nasce protegido, sem depender de alguém lembrar.
    /// </summary>
    /// <remarks>
    ///     Uma requisição sem token válido nunca chega a um controller: o middleware de autorização
    ///     responde 401 com o corpo vazio e um header <c>WWW-Authenticate</c>, e o
    ///     <c>UseStatusCodePages</c> o transforma num ProblemDetails com <c>Request.Unauthorized</c>.
    ///     Qual usuário pode ver quais dados não é decidido aqui, e sim na Application
    ///     (<c>AuthorizationDecorator</c>), a partir do <see cref="ICurrentUser"/> registrado abaixo.
    /// </remarks>
    private static void AddAuthentication(IServiceCollection services)
    {
        // O scheme padrão só encaminha: para o validador do token próprio
        // ou, quando o token vem do Entra ID, para o validador do Entra.
        services.AddAuthentication(BearerSchemeSelector.PolicyScheme)
                .AddJwtBearer(BearerSchemeSelector.LocalScheme)
                .AddJwtBearer(BearerSchemeSelector.EntraIdScheme)
                .AddPolicyScheme(BearerSchemeSelector.PolicyScheme,
                                 "Token da API ou do Entra ID",
                                 ConfigurePolicyScheme);

        // Opcional: sem a seção EntraId, só o token próprio é aceito.
        services.AddOptions<EntraIdOptions>()
                .BindConfiguration(EntraIdOptions.SectionName);

        services.AddOptions<JwtBearerOptions>(
                    BearerSchemeSelector.EntraIdScheme)
                .Configure<IOptions<EntraIdOptions>>(ConfigureEntraIdBearer);

        // Configurado a partir de JwtOptions (lido e validado pelo AddInfrastructure) no primeiro uso,
        // para os testes poderem mudar as configurações depois que o AddPresentation roda.
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
                .Configure<IOptions<JwtOptions>>(ConfigureJwtBearer);

        AuthorizationPolicy requireAuthenticatedUser = new AuthorizationPolicyBuilder()
                                                           .RequireAuthenticatedUser()
                                                           .Build();

        services.AddAuthorizationBuilder()
                .SetFallbackPolicy(requireAuthenticatedUser);

        // Como a Application enxerga quem chama (o AuthorizationDecorator e os campos de auditoria o leem),
        // montado a partir do token. Um singleton: não guarda estado e lê o HttpContext do ambiente a cada
        // acesso, então o interceptor de auditoria (singleton) pode depender dele. Registrado antes do
        // AddInfrastructure, cujo fallback anônimo (TryAdd) então fica de fora.
        services.AddHttpContextAccessor();
        services.AddSingleton<ICurrentUser, HttpContextCurrentUser>();

        static void ConfigureJwtBearer(JwtBearerOptions bearer, IOptions<JwtOptions> jwtOptions)
        {
            JwtOptions jwt = jwtOptions.Value;
            SymmetricSecurityKey signingKey = jwt.CreateSigningKey();

            // Mantém os nomes das claims como estão no token ("sub"), em vez de renomeá-los para
            // as URIs longas do WS-* (http://schemas.xmlsoap.org/.../nameidentifier).
            bearer.MapInboundClaims = false;

            bearer.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = jwt.Issuer,
                ValidAudience = jwt.Audience,
                IssuerSigningKey = signingKey,
                // Só o algoritmo que o emissor usa: um token assinado de qualquer outro jeito (ou "none") é rejeitado.
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                // Tolerância para relógios que discordam um pouco; o padrão (5 min) esticaria
                // a validade de todo token nesse tanto.
                ClockSkew = TimeSpan.FromSeconds(30),
                NameClaimType = AccessTokenClaims.Subject,
                // O ClaimsPrincipal.IsInRole (e o [Authorize(Roles = ...)]) leem esta claim.
                RoleClaimType = AccessTokenClaims.Role
            };
        }

        static void ConfigurePolicyScheme(PolicySchemeOptions policy)
        {
            policy.ForwardDefaultSelector = SelectScheme;
        }

        // Roda a cada requisição: lê as opções do Entra e o header.
        static string SelectScheme(HttpContext context)
        {
            EntraIdOptions entraId = context.RequestServices
                .GetRequiredService<IOptions<EntraIdOptions>>()
                .Value;
            string? authorization = context.Request.Headers.Authorization;

            string scheme = BearerSchemeSelector.Select(authorization, entraId);

            return scheme;
        }

        // Por quê não há chave aqui: a authority (o tenant) publica as chaves
        // públicas que assinam os tokens, e o JwtBearer as baixa e renova
        // sozinho (OpenID Connect discovery).
        static void ConfigureEntraIdBearer(JwtBearerOptions bearer,
                                           IOptions<EntraIdOptions> options)
        {
            EntraIdOptions entraId = options.Value;

            if (!entraId.IsConfigured)
            {
                return;
            }

            bearer.Authority = entraId.Issuer;
            bearer.MapInboundClaims = false;

            bearer.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = entraId.Issuer,
                // Tokens v2: a audiência é o client id do registro da API.
                ValidAudience = entraId.ClientId,
                ClockSkew = TimeSpan.FromSeconds(30),
                // oid: o id do objeto (usuário ou aplicação) no Entra.
                NameClaimType = EntraIdClaims.ObjectId,
                // As app roles atribuídas no Entra chegam na claim "roles":
                // a app role "Admin" vale como o UserRole.Admin da API.
                RoleClaimType = EntraIdClaims.Roles
            };
        }
    }

    /// <summary>
    ///     Os controllers, configurados para uma entrada inválida sempre chegar ao cliente no mesmo
    ///     formato ValidationProblemDetails, com códigos de erro e textos em português.
    /// </summary>
    private static void AddControllers(IServiceCollection services)
    {
        services.AddControllers(ConfigureMvc)
                .ConfigureApiBehaviorOptions(ConfigureApiBehavior)
                .AddJsonOptions(ConfigureJson);

        static void ConfigureMvc(MvcOptions options)
        {
            // Campos ausentes/nulos precisam chegar ao pipeline do FluentValidation, que responde com os
            // códigos de erro do domínio; senão o MVC rejeita antes as strings não anuláveis, em outro formato.
            options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;

            // As mensagens do model binding (corpo vazio, valor que não converte para o tipo...) em português.
            FrameworkMessages.Apply(options.ModelBindingMessageProvider);
        }

        // Uma entrada que o MVC nem consegue ler (por exemplo, JSON malformado) é respondida pelo
        // InvalidRequestResponse, no mesmo formato dos erros de validação e com o código Request.Invalid.
        static void ConfigureApiBehavior(ApiBehaviorOptions options) =>
            options.InvalidModelStateResponseFactory = InvalidRequestResponse.Create;

        // As mensagens do leitor de JSON podem citar tipos internos ("could not be converted to
        // CqrsApiExample.Contracts..."); em vez delas, o cliente recebe uma mensagem genérica sob o caminho do JSON.
        static void ConfigureJson(JsonOptions options) =>
            options.AllowInputFormatterExceptionMessages = false;
    }

    /// <summary>
    ///     Toda resposta de erro é um ProblemDetails com <c>errorCodes</c>, quem quer que a escreva:
    ///     um controller, o framework ou o handler global de exceções.
    /// </summary>
    private static void AddErrorResponses(IServiceCollection services)
    {
        // Problemas escritos pelo MVC (controllers, 415...): adiciona errorCodes e traceId, com títulos em português.
        services.AddSingleton<ProblemDetailsFactory, CqrsApiExampleProblemDetailsFactory>();

        // Problemas escritos fora do MVC, pelo IProblemDetailsService (UseStatusCodePages, o handler de exceções).
        services.AddProblemDetails(options => options.CustomizeProblemDetails = CompleteFrameworkProblem);

        // Exceções inesperadas: logadas uma vez, respondidas com um 500 (General.Unexpected) ou um 499 se canceladas.
        services.AddExceptionHandler<GlobalExceptionHandler>();
    }

    /// <summary>
    ///     Problemas escritos fora do MVC (por exemplo, pelo UseStatusCodePages para uma rota
    ///     desconhecida ou um método errado) recebem o título em português e o código de erro de
    ///     requisição correspondente, como todos os outros problemas.
    /// </summary>
    private static void CompleteFrameworkProblem(ProblemDetailsContext context)
    {
        ProblemDetails problem = context.ProblemDetails;

        // Os erros da aplicação (User.*) já foram adicionados, com o título deles; eles têm precedência.
        if (problem.Extensions.ContainsKey(ErrorCodesKey))
        {
            return;
        }

        // Uma resposta vazia do roteamento ainda não tem Status, então vale o status code da resposta.
        int statusCode = problem.Status ?? context.HttpContext.Response.StatusCode;

        // O framework preenche o título com a frase do status em inglês; troca pela versão em português.
        problem.Title = FrameworkMessages.TitleFor(statusCode) ?? problem.Title;

        Error? error = RequestErrors.ForStatusCode(statusCode);

        // Só 401, 403, 404, 405, 415 e 429 têm um erro de requisição; qualquer outro status fica sem código.
        if (error is null)
        {
            return;
        }

        string[] errorCodes = [error.Code];
        problem.Extensions[ErrorCodesKey] = errorCodes;
    }
}
