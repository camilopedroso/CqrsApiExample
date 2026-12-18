using CqrsApiExample.Domain.UserAggregate;
using CqrsApiExample.Infrastructure.Data;
using CqrsApiExample.Infrastructure.Persistence;
using CqrsApiExample.Infrastructure.Persistence.Ado;
using CqrsApiExample.Tests.Shared;
using FluentAssertions;
using Microsoft.Data.SqlClient;

namespace CqrsApiExample.Infrastructure.IntegrationTests.Persistence;

/// <summary>
///     O login de banco da API (membro de cqrs_api_app_role, criado pelas migrations) pode
///     ler e gravar linhas nos próprios schemas, e nada mais.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class LeastPrivilegeTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private readonly TestDatabase _database = new(sqlServer);
    private string _applicationConnectionString = null!;

    public async Task InitializeAsync()
    {
        await _database.CreateAsync();

        // Um login próprio por teste: logins valem para o servidor todo e o container é compartilhado.
        _applicationConnectionString = new SqlConnectionStringBuilder(_database.ConnectionString)
        {
            UserID = $"app_{Guid.NewGuid():N}",
            Password = "Test_App_Passw0rd!"
        }.ConnectionString;

        await DevelopmentDatabaseLogin.EnsureAsync(_database.ConnectionString, _applicationConnectionString, default);
    }

    public Task DisposeAsync() => _database.DeleteAsync();

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task Application_Login_Can_Write_And_Read_Users_And_Outbox_Rows()
    {
        // Arrange: o provider ADO.NET com o login restrito
        var connections = new SqlConnectionFactory(_applicationConnectionString);
        var changes = new AggregateChangeSet();
        var repository = new AdoUserRepository(connections, changes);
        var unitOfWork = new AdoUnitOfWork(connections, changes, _database.Clock, _database.CurrentUser);
        var user = User.Create("John", "Doe", "john@doe.com", "hashed-password").Value;

        // Act: Accounts (o usuário) e Messaging (sua linha do outbox) numa só transação
        repository.Add(user);
        await unitOfWork.SaveChangesAsync(default);
        var page = await new AdoUserQueries(connections).GetPageAsync(1, 10, default);

        // Assert
        page.Items.Should().ContainSingle(saved => saved.Id == user.Id);
        (await ScalarAsync("SELECT COUNT(*) FROM [Messaging].[OutboxMessages]")).Should().Be(1);
    }

    [Theory]
    [Trait("Category", "Persistence")]
    [InlineData("CREATE TABLE [Accounts].[Intruder] ([Id] int)")]
    [InlineData("DROP TABLE [Accounts].[Users]")]
    [InlineData("ALTER TABLE [Accounts].[Users] ADD [Extra] int NULL")]
    [InlineData("SELECT COUNT(*) FROM [dbo].[__EFMigrationsHistory]")]
    [InlineData("CREATE LOGIN [intruder] WITH PASSWORD = 'Intruder_Passw0rd!'")]
    [InlineData("GRANT CONTROL ON SCHEMA::[Accounts] TO [public]")]
    public async Task Application_Login_Cannot_Change_The_Schema_Or_Leave_Its_Schemas(string sql)
    {
        // Act
        var act = () => ScalarAsync(sql);

        // Assert: o SQL Server recusa com um erro de permissão, qualquer que seja o comando
        await act.Should().ThrowAsync<SqlException>();
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task EnsureAsync_Is_Idempotent_And_Skips_The_Migrations_Login()
    {
        // Act: uma segunda execução, e uma em que a própria API usa o login das migrations
        await DevelopmentDatabaseLogin.EnsureAsync(_database.ConnectionString, _applicationConnectionString, default);
        await DevelopmentDatabaseLogin.EnsureAsync(_database.ConnectionString, _database.ConnectionString, default);

        // Assert: continua exatamente um membro no papel
        await using var connection = new SqlConnection(_database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "SELECT COUNT(*) FROM sys.database_role_members WHERE role_principal_id = DATABASE_PRINCIPAL_ID(N'cqrs_api_app_role')",
            connection);
        ((int)(await command.ExecuteScalarAsync())!).Should().Be(1);
    }

    private async Task<int> ScalarAsync(string sql)
    {
        await using var connection = new SqlConnection(_applicationConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        var result = await command.ExecuteScalarAsync();
        return result is int count ? count : 0;
    }
}
