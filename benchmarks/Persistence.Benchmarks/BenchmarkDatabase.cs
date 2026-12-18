using CqrsApiExample.Domain.UserAggregate;
using CqrsApiExample.Infrastructure.Authentication;
using CqrsApiExample.Infrastructure.Persistence;
using CqrsApiExample.Infrastructure.Persistence.DataModels;
using CqrsApiExample.Infrastructure.Persistence.Interceptors;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Testcontainers.MsSql;

namespace CqrsApiExample.Persistence.Benchmarks;

/// <summary>
///     O SQL Server em que os benchmarks rodam. Por padrão, um container
///     descartável (Testcontainers, então o Docker é necessário); defina
///     <c>BENCHMARK_CONNECTION_STRING</c> para usar um servidor existente.
///     Leitura e escrita usam bancos separados, para os inserts dos benchmarks
///     de escrita nunca mudarem o que os benchmarks de leitura devolvem.
/// </summary>
internal sealed class BenchmarkDatabase : IAsyncDisposable
{
    public const int SeededUsers = 100;
    private const string ConnectionStringVariable = "BENCHMARK_CONNECTION_STRING";

    private readonly MsSqlContainer? _container;

    private BenchmarkDatabase(MsSqlContainer? container, string serverConnectionString)
    {
        _container = container;
        ReadsConnectionString = WithDatabase(serverConnectionString, "PersistenceBenchmarks_Reads");
        WritesConnectionString = WithDatabase(serverConnectionString, "PersistenceBenchmarks_Writes");
    }

    /// <summary>Definido pelo <see cref="StartAsync"/>; os benchmarks rodam no mesmo processo e o leem daqui.</summary>
    public static BenchmarkDatabase Current { get; private set; } = null!;

    public string ReadsConnectionString { get; }

    public string WritesConnectionString { get; }

    public static async Task<BenchmarkDatabase> StartAsync()
    {
        var connectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable);
        MsSqlContainer? container = null;

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Console.WriteLine($"Starting a SQL Server container ({ConnectionStringVariable} not set)...");
            // A mesma imagem do compose.yaml e dos testes de integração.
            container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
            await container.StartAsync();
            connectionString = container.GetConnectionString();
        }

        var database = new BenchmarkDatabase(container, connectionString);
        await database.PrepareAsync(database.ReadsConnectionString, seed: true);
        await database.PrepareAsync(database.WritesConnectionString, seed: false);

        Current = database;
        return database;
    }

    /// <summary>A mesma configuração de EF Core do <c>AddPersistence</c>: retentativas e o interceptor de auditoria.</summary>
    public static DbContextOptions<ApplicationDbContext> EfCoreOptions(string connectionString) =>
        new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connectionString,
                          sqlServer => sqlServer.EnableRetryOnFailure(maxRetryCount: 3,
                                                                      maxRetryDelay: TimeSpan.FromSeconds(5),
                                                                      errorNumbersToAdd: null))
            .AddInterceptors(new AuditableEntityInterceptor(TimeProvider.System, new AnonymousCurrentUser()))
            .Options;

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    private async Task PrepareAsync(string connectionString, bool seed)
    {
        await using var context = new ApplicationDbContext(EfCoreOptions(connectionString));
        // Um banco limpo a cada execução, para os resultados serem comparáveis entre execuções.
        await context.Database.EnsureDeletedAsync();
        await context.Database.MigrateAsync();

        if (!seed)
        {
            return;
        }

        for (var i = 0; i < SeededUsers; i++)
        {
            var user = User.Create($"Name{i}", $"Surname{i}", $"user{i}@benchmark.com", "hashed-password").Value;
            UserDataModel dataModel = DataModelMapper.ToDataModel(user);
            context.Users.Add(dataModel);
        }

        await context.SaveChangesAsync();
    }

    private static string WithDatabase(string connectionString, string database) =>
        new SqlConnectionStringBuilder(connectionString) { InitialCatalog = database }.ConnectionString;
}
