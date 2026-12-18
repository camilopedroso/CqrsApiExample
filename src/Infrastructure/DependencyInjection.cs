using CqrsApiExample.Application.Common.Interfaces.Authentication;
using CqrsApiExample.Application.Common.Interfaces.Notifications;
using CqrsApiExample.Application.Common.Interfaces.Persistence;
using CqrsApiExample.Infrastructure.Authentication;
using CqrsApiExample.Infrastructure.Notifications;
using CqrsApiExample.Infrastructure.Outbox;
using CqrsApiExample.Infrastructure.Persistence;
using CqrsApiExample.Infrastructure.Persistence.Ado;
using CqrsApiExample.Infrastructure.Persistence.Decorators;
using CqrsApiExample.Infrastructure.Persistence.Instrumentation;
using CqrsApiExample.Infrastructure.Persistence.Interceptors;
using CqrsApiExample.Infrastructure.Persistence.Queries;
using CqrsApiExample.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CqrsApiExample.Infrastructure;

/// <summary>
///     Registra a camada Infrastructure: o relógio e o envio de email
///     (<see cref="AddInfrastructure"/>), e as implementações de persistência por trás das
///     abstrações da Application, mais o outbox (<see cref="AddPersistence"/>).
/// </summary>
/// <remarks>
///     Chamado no <c>Program.cs</c>, como parte de
///     <c>AddPresentation().AddApplication().AddInfrastructure().AddPersistence(config)</c>.
///     As implementações são <c>internal</c>: as outras camadas só enxergam as interfaces
///     registradas aqui.
/// </remarks>
public static class DependencyInjection
{
    private const string ConnectionStringName = "Database";
    private const string ProviderKey = $"{PersistenceOptions.SectionName}:Provider";

    /// <summary>
    ///     Serviços que não são de persistência: o relógio, o envio de email, e o hash de senhas
    ///     e a emissão de tokens da autenticação.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        // O relógio que todas as camadas usam (CreatedAt, agenda do outbox, horários do token); os testes o trocam por um controlável.
        services.AddSingleton(TimeProvider.System);

        // Loga o email em vez de enviá-lo; os testes de integração da API o trocam pelo FakeEmailSender.
        services.AddScoped<IEmailSender, LoggingEmailSender>();

        AddAuthentication(services);

        return services;
    }

    /// <summary>
    ///     Hash de senhas com PBKDF2 e tokens de acesso JWT. A seção <c>Jwt</c> é lida quando é
    ///     usada pela primeira vez (assim os testes podem acrescentar configurações depois) e
    ///     validada na inicialização.
    /// </summary>
    private static void AddAuthentication(IServiceCollection services)
    {
        services.AddOptions<JwtOptions>()
                .BindConfiguration(JwtOptions.SectionName)
                .Validate(options => !string.IsNullOrWhiteSpace(options.Issuer),
                          $"{JwtOptions.SectionName}:Issuer é obrigatório.")
                .Validate(options => !string.IsNullOrWhiteSpace(options.Audience),
                          $"{JwtOptions.SectionName}:Audience é obrigatório.")
                .Validate(options => options.HasValidSigningKey(),
                          $"{JwtOptions.SectionName}:SigningKey deve ter pelo menos {JwtOptions.MinimumSigningKeyBytes} bytes. " +
                          $"Informe-a por ambiente (ex.: {JwtOptions.SectionName}__SigningKey); ela não está no appsettings.json de propósito.")
                .Validate(options => options.AccessTokenLifetime > TimeSpan.Zero,
                          $"{JwtOptions.SectionName}:AccessTokenLifetime deve ser positivo.")
                .ValidateOnStart();

        // Os dois não guardam estado: uma instância para a aplicação inteira.
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<IAccessTokenIssuer, JwtAccessTokenIssuer>();

        // Quem está autenticado, para os campos de auditoria. A API registra o real antes (a partir
        // do token); sem a API (benchmarks, testes), ninguém está.
        services.TryAddSingleton<ICurrentUser, AnonymousCurrentUser>();
    }

    /// <summary>
    ///     Registra os dois providers de persistência (EF Core e ADO.NET), a flag
    ///     <c>Persistence:Provider</c> que escolhe um deles, a instrumentação que o mede
    ///     e o outbox que entrega os eventos de domínio.
    /// </summary>
    public static IServiceCollection AddPersistence(this IServiceCollection services,
                                                    IConfiguration configs)
    {
        AddProviderOption(services, configs);

        // Os agregados guardados pelos repositórios até o SaveChangesAsync,
        // nos dois providers: o repositório adiciona, a unit of work grava.
        services.AddScoped<AggregateChangeSet>();

        AddEfCore(services, configs);
        AddAdo(services, configs);
        AddInstrumentationDecorators(services);
        AddOutbox(services);

        return services;
    }

    /// <summary>
    ///     Persistence:Provider (EfCore | Ado) escolhe a implementação por trás das abstrações.
    ///     É lida tardiamente, então configurações acrescentadas depois do AddPersistence (por
    ///     exemplo, pelos testes) ainda valem; o ValidateOnStart faz um valor inválido parar a
    ///     aplicação na inicialização.
    /// </summary>
    private static void AddProviderOption(IServiceCollection services, IConfiguration configs)
    {
        services.AddOptions<PersistenceOptions>()
                .Configure(ConfigureProvider)
                .ValidateOnStart();

        void ConfigureProvider(PersistenceOptions options)
        {
            string? configuredProvider = configs[ProviderKey];
            options.Provider = ParseProvider(configuredProvider);
        }
    }

    /// <summary>
    ///     EF Core: o DbContext com retentativas, o interceptor de auditoria e logs de falha mais
    ///     discretos, mais as implementações EF do repositório, da unit of work e das queries.
    /// </summary>
    private static void AddEfCore(IServiceCollection services, IConfiguration configs)
    {
        // Preenche CreatedAt/CreatedBy/ModifiedAt/ModifiedBy no SaveChanges. Uma instância serve a
        // todos os contextos: ela lê o relógio e o ICurrentUser (singletons) na hora de salvar.
        services.AddSingleton<AuditableEntityInterceptor>();

        // Um DbContext por escopo (requisição), compartilhado pelo repositório, pela unit of work e pelas queries.
        services.AddDbContext<ApplicationDbContext>(ConfigureDbContext);

        // Registrados pelos tipos concretos, não pelas interfaces: o Select (veja AddInstrumentationDecorators)
        // escolhe o do EF Core ou o do ADO.NET para cada interface. Só o escolhido chega a ser criado.
        services.AddScoped<UserRepository>();
        services.AddScoped<UnitOfWork>();
        services.AddScoped<UserQueries>();

        void ConfigureDbContext(IServiceProvider serviceProvider, DbContextOptionsBuilder options)
        {
            // Lida aqui, e não quando o AddPersistence roda, para os testes poderem defini-la depois.
            string connectionString = GetConnectionString(configs);
            AuditableEntityInterceptor auditInterceptor =
                serviceProvider.GetRequiredService<AuditableEntityInterceptor>();

            options.UseSqlServer(connectionString, ConfigureSqlServer)
                   .AddInterceptors(auditInterceptor)
                   .ConfigureWarnings(LowerFailureLogs);
        }

        // Tenta de novo as falhas transitórias do SQL Server (por exemplo, uma conexão derrubada ou
        // um failover). É curto de propósito: com o banco realmente fora, a requisição deve falhar em
        // segundos, não em minutos. O AdoRetry usa os mesmos limites.
        static void ConfigureSqlServer(SqlServerDbContextOptionsBuilder sqlServer)
        {
            TimeSpan maxRetryDelay = TimeSpan.FromSeconds(5);

            sqlServer.EnableRetryOnFailure(maxRetryCount: 3,
                                           maxRetryDelay: maxRetryDelay,
                                           errorNumbersToAdd: null);
        }

        // Um comando que falha vira um erro esperado (UnitOfWork) ou chega ao
        // handler global de exceções, que o loga; os logs do próprio EF duplicariam isso.
        static void LowerFailureLogs(WarningsConfigurationBuilder warnings) =>
            warnings.Log((CoreEventId.SaveChangesFailed, LogLevel.Debug),
                         (CoreEventId.QueryIterationFailed, LogLevel.Debug),
                         (RelationalEventId.CommandError, LogLevel.Debug));
    }

    /// <summary>
    ///     ADO.NET: SQL escrito à mão sobre o mesmo banco e o mesmo schema (que pertence às migrations do EF).
    /// </summary>
    private static void AddAdo(IServiceCollection services, IConfiguration configs)
    {
        // Uma factory, para a connection string ser lida no primeiro uso, como a do DbContext.
        services.AddSingleton(CreateConnectionFactory);

        // Pelo tipo concreto, como os do EF Core; o Select os escolhe quando Persistence:Provider é Ado.
        services.AddScoped<AdoUserRepository>();
        services.AddScoped<AdoUnitOfWork>();
        services.AddScoped<AdoUserQueries>();

        SqlConnectionFactory CreateConnectionFactory(IServiceProvider _)
        {
            string connectionString = GetConnectionString(configs);

            return new SqlConnectionFactory(connectionString);
        }
    }

    /// <summary>
    ///     O que a aplicação recebe: o provider configurado, envolvido pelos decorators de
    ///     instrumentação, para os dois providers serem logados e medidos do mesmo jeito.
    /// </summary>
    private static void AddInstrumentationDecorators(IServiceCollection services)
    {
        // Dono do meter (CqrsApiExample.Persistence) e do histograma de duração.
        services.AddSingleton<PersistenceInstrumentation>();

        services.AddScoped<IUserRepository>(CreateUserRepository);
        services.AddScoped<IUnitOfWork>(CreateUnitOfWork);
        services.AddScoped<IUserQueries>(CreateUserQueries);

        // *strategy*
        static IUserRepository CreateUserRepository(IServiceProvider provider)
        {
            IUserRepository inner = Select<IUserRepository, UserRepository, AdoUserRepository>(provider);
            PersistenceInstrumentation instrumentation = provider.GetRequiredService<PersistenceInstrumentation>();

            return new UserRepositoryInstrumentationDecorator(inner, instrumentation);
        }

        // *strategy*
        static IUnitOfWork CreateUnitOfWork(IServiceProvider provider)
        {
            IUnitOfWork inner = Select<IUnitOfWork, UnitOfWork, AdoUnitOfWork>(provider);
            PersistenceInstrumentation instrumentation = provider.GetRequiredService<PersistenceInstrumentation>();

            //*decorator*
            return new UnitOfWorkInstrumentationDecorator(inner, instrumentation);
        }

        // *strategy*
        static IUserQueries CreateUserQueries(IServiceProvider provider)
        {
            IUserQueries inner = Select<IUserQueries, UserQueries, AdoUserQueries>(provider);
            PersistenceInstrumentation instrumentation = provider.GetRequiredService<PersistenceInstrumentation>();

            return new UserQueriesInstrumentationDecorator(inner, instrumentation);
        }
    }

    /// <summary>
    ///     Os eventos de domínio são gravados junto com as alterações (UnitOfWork) e tratados em
    ///     segundo plano: o hosted service roda o <see cref="OutboxProcessor"/> em loop. O processor
    ///     sempre usa o EF Core, qualquer que seja o provider.
    /// </summary>
    private static void AddOutbox(IServiceCollection services)
    {
        // Intervalo de polling, tamanho do lote, lease e backoff; os padrões ficam em OutboxOptions.
        services.AddOptions<OutboxOptions>();

        // Scoped: o background service cria um escopo (e um DbContext) por lote.
        services.AddScoped<OutboxProcessor>();
        services.AddHostedService<OutboxBackgroundService>();
    }

    private static string GetConnectionString(IConfiguration configs)
    {
        string? connectionString = configs.GetConnectionString(ConnectionStringName);

        // O appsettings.json não tem connection string de propósito: cada ambiente precisa informar a sua.
        return connectionString
               ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' não encontrada.");
    }

    private static PersistenceProvider ParseProvider(string? value)
    {
        // Sem configuração: o EF Core é o padrão.
        if (string.IsNullOrWhiteSpace(value))
        {
            return PersistenceProvider.EfCore;
        }

        bool parsed = Enum.TryParse(value, ignoreCase: true, out PersistenceProvider provider);

        // O IsDefined rejeita números que não são um provider ("5"), que o TryParse aceita.
        if (parsed && Enum.IsDefined(provider))
        {
            return provider;
        }

        string validValues = string.Join(", ", Enum.GetNames<PersistenceProvider>());
        string message = $"'{value}' não é um {ProviderKey} válido. Use um destes: {validValues}.";

        throw new InvalidOperationException(message);
    }

    /// <summary>
    ///     Resolve a implementação de <typeparamref name="TService"/> do provider configurado.
    ///     As duas estão registradas; só a escolhida é criada.
    /// </summary>
    private static TService Select<TService, TEfCore, TAdo>(IServiceProvider provider)
        where TService : notnull
        where TEfCore : TService
        where TAdo : TService
    {
        PersistenceOptions options = provider.GetRequiredService<IOptions<PersistenceOptions>>().Value;

        TService service = options.Provider switch
        {
            PersistenceProvider.Ado => provider.GetRequiredService<TAdo>(),
            _ => provider.GetRequiredService<TEfCore>()
        };

        return service;
    }
}
