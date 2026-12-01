using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace CqrsApiExample.Tests.Shared;

/// <summary>
///     Um container SQL Server por assembly de testes (compartilhado por uma
///     collection do xUnit). Cada chamador recebe o próprio banco, então os testes não dividem
///     dados. Exige Docker.
/// </summary>
/// <remarks>Incluído por link nos projetos de testes de integração; veja tests/Shared.</remarks>
public sealed class SqlServerFixture : IAsyncLifetime
{
    // A mesma imagem do compose.yaml. O SQL Server não tem imagem ARM; no Apple Silicon ele roda emulado.
    private readonly MsSqlContainer _container =
        new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public Task InitializeAsync() => _container.StartAsync();

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    /// <summary>Connection string para um banco novo; as migrations o criam no primeiro uso.</summary>
    public string CreateDatabaseConnectionString()
    {
        return new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = $"tests_{Guid.NewGuid():N}"
        }.ConnectionString;
    }
}
