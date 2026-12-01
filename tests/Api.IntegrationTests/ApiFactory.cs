using System.Collections.Concurrent;
using System.Net.Http.Headers;
using CqrsApiExample.Application.Auth;
using CqrsApiExample.Application.Common.Interfaces.Authentication;
using CqrsApiExample.Application.Common.Interfaces.Notifications;
using CqrsApiExample.Domain.UserAggregate;
using CqrsApiExample.Infrastructure.Outbox;
using CqrsApiExample.Tests.Shared;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace CqrsApiExample.Api.IntegrationTests;

/// <summary>
///     Um container SQL Server e uma API para o assembly inteiro. Os testes que
///     precisam de serviços diferentes criam a própria API com <see cref="CreateFactory"/>,
///     que continua usando o mesmo container (com um banco só dela).
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    private readonly SqlServerFixture _sqlServer = new();

    /// <summary>
    ///     A API com <c>Persistence:Provider=EfCore</c>, definido explicitamente: o appsettings.json escolhe
    ///     Ado, então sem isso as duas suítes de endpoints rodariam contra o ADO.NET.
    /// </summary>
    public ApiFactory Factory { get; private set; } = null!;

    /// <summary>A mesma API com <c>Persistence:Provider=Ado</c>, num banco só dela.</summary>
    public ApiFactory AdoFactory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _sqlServer.InitializeAsync();
        Factory = CreateFactory(settings: new Dictionary<string, string?> { ["Persistence:Provider"] = "EfCore" });
        AdoFactory = CreateFactory(settings: new Dictionary<string, string?> { ["Persistence:Provider"] = "Ado" });
    }

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        await AdoFactory.DisposeAsync();
        await _sqlServer.DisposeAsync();
    }

    /// <summary>
    ///     A API como roda em Development: migrations e seed com o login de administrador (sa), e a
    ///     aplicação com um login de privilégio mínimo que a inicialização cria (um novo por factory, porque
    ///     logins valem para o servidor todo).
    /// </summary>
    public ApiFactory CreateLeastPrivilegeFactory()
    {
        var adminConnectionString = _sqlServer.CreateDatabaseConnectionString();
        var applicationConnectionString = new SqlConnectionStringBuilder(adminConnectionString)
        {
            UserID = $"app_{Guid.NewGuid():N}",
            Password = "Test_App_Passw0rd!"
        }.ConnectionString;

        return new ApiFactory(adminConnectionString,
                              settings: new Dictionary<string, string?>
                              {
                                  ["ConnectionStrings:Database"] = applicationConnectionString,
                                  ["ConnectionStrings:Migrations"] = adminConnectionString
                              });
    }

    public ApiFactory CreateFactory(Action<IServiceCollection>? configureServices = null,
                                    IReadOnlyDictionary<string, string?>? settings = null)
    {
        return new ApiFactory(_sqlServer.CreateDatabaseConnectionString(), configureServices, settings);
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "API";
}

/// <summary>
///     Roda a API real no ambiente Development, então as migrations e o seed
///     são aplicados na inicialização, contra um banco SQL Server só dela, com os emails
///     capturados em memória.
/// </summary>
public sealed class ApiFactory(string connectionString,
                               Action<IServiceCollection>? configureServices = null,
                               IReadOnlyDictionary<string, string?>? settings = null) : WebApplicationFactory<Program>
{
    public FakeEmailSender Emails { get; } = new();

    /// <summary>
    ///     Um cliente que envia um token de acesso válido, emitido direto pelo emissor da própria API, para um
    ///     teste que não é sobre autenticação não pagar por um cadastro e um login.
    ///     O token é para <paramref name="userId"/> (um id aleatório por padrão: nada confere se
    ///     o usuário existe), com <paramref name="role"/>.
    /// </summary>
    public HttpClient CreateAuthenticatedClient(Guid? userId = null, UserRole role = UserRole.Member)
    {
        var issuer = Services.GetRequiredService<IAccessTokenIssuer>();
        var accessToken = issuer.Issue(new UserCredentialsDto(userId ?? Guid.NewGuid(), "unused-hash", role));

        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken.AccessToken);
        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Database", connectionString);
        // O appsettings.Development.json aponta Migrations para o container local; aqui as duas usam o banco
        // de teste (depois o CreateLeastPrivilegeFactory dá à aplicação um login próprio).
        builder.UseSetting("ConnectionStrings:Migrations", connectionString);
        builder.UseSetting("Logging:LogLevel:Default", "Warning");
        // Os testes dividem um único endereço de cliente (o TestServer não tem nenhum), então os limites reais
        // os barrariam; o RateLimitingTests define limites baixos de propósito.
        builder.UseSetting("RateLimiting:Global:TokenLimit", "100000");
        builder.UseSetting("RateLimiting:Authentication:TokenLimit", "100000");
        foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IEmailSender>(Emails);
            // Outbox rápido, para os efeitos em segundo plano aparecerem logo nos testes.
            services.Configure<OutboxOptions>(options =>
            {
                options.PollingInterval = TimeSpan.FromMilliseconds(100);
                options.BaseRetryDelay = TimeSpan.FromMilliseconds(200);
            });
            configureServices?.Invoke(services);
        });
    }
}

public sealed class FakeEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<(string To, string Subject)> _sent = new();
    private readonly ConcurrentDictionary<string, int> _failuresLeft = new();
    private readonly ConcurrentDictionary<string, int> _failedAttempts = new();

    public IReadOnlyCollection<(string To, string Subject)> Sent => _sent;

    /// <summary>Faz os próximos <paramref name="times"/> envios para este endereço falharem.</summary>
    public void FailFor(string to, int times) => _failuresLeft[to] = times;

    public int FailedAttempts(string to) => _failedAttempts.GetValueOrDefault(to);

    public Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken)
    {
        if (_failuresLeft.TryGetValue(to, out var left) && left > 0)
        {
            _failuresLeft[to] = left - 1;
            _failedAttempts.AddOrUpdate(to, 1, (_, count) => count + 1);
            throw new InvalidOperationException("The email service is unavailable.");
        }

        _sent.Enqueue((to, subject));
        return Task.CompletedTask;
    }
}
