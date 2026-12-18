using CqrsApiExample.Application.Common.Interfaces.Authentication;
using CqrsApiExample.Infrastructure.Persistence;
using CqrsApiExample.Infrastructure.Persistence.Ado;
using CqrsApiExample.Infrastructure.Persistence.Interceptors;
using CqrsApiExample.Infrastructure.Persistence.Repositories;
using CqrsApiExample.Tests.Shared;
using Microsoft.EntityFrameworkCore;

namespace CqrsApiExample.Infrastructure.IntegrationTests;

/// <summary>Um banco migrado só dele, e um relógio que o teste adianta.</summary>
internal sealed class TestDatabase(SqlServerFixture sqlServer)
{
    public static readonly DateTimeOffset Start = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    private readonly string _connectionString = sqlServer.CreateDatabaseConnectionString();

    /// <summary>O banco pelo login de administrador (sa): o que as migrations usam.</summary>
    public string ConnectionString => _connectionString;

    public TestClock Clock { get; } = new(Start);

    /// <summary>Quem os campos de auditoria registram; anônimo até um teste autenticar alguém.</summary>
    public TestCurrentUser CurrentUser { get; } = new();

    public async Task CreateAsync()
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
    }

    public async Task DeleteAsync()
    {
        await using var context = CreateContext();
        await context.Database.EnsureDeletedAsync();
    }

    public ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(_connectionString)
            .AddInterceptors(new AuditableEntityInterceptor(Clock, CurrentUser))
            .Options;

        return new ApplicationDbContext(options);
    }

    /// <summary>O provider EF Core sobre um contexto: o repositório e a unit of work dividem um change set.</summary>
    public EfScope CreateEfScope(ApplicationDbContext context)
    {
        var changes = new AggregateChangeSet();
        var scope = new EfScope(new UserRepository(context, changes),
                                new UnitOfWork(context, changes, Clock));
        return scope;
    }

    /// <summary>O provider ADO.NET para um escopo: o repositório e a unit of work dividem um change set.</summary>
    public AdoScope CreateAdoScope(AdoWriteMode mode = AdoWriteMode.Batched)
    {
        var connections = new SqlConnectionFactory(_connectionString);
        var changes = new AggregateChangeSet();
        return new AdoScope(new AdoUserRepository(connections, changes),
                            new AdoUnitOfWork(connections, changes, Clock, CurrentUser, mode),
                            new AdoUserQueries(connections));
    }
}

internal sealed record EfScope(UserRepository Repository, UnitOfWork UnitOfWork);

internal sealed record AdoScope(AdoUserRepository Repository, AdoUnitOfWork UnitOfWork, AdoUserQueries Queries);

/// <summary>Um <see cref="ICurrentUser"/> que um teste pode autenticar e desautenticar.</summary>
internal sealed class TestCurrentUser : ICurrentUser
{
    public Guid? Id { get; set; }

    public bool IsAuthenticated => Id is not null;

    public bool IsInRole(string role) => false;
}

internal sealed class TestClock(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; private set; } = start;

    public override DateTimeOffset GetUtcNow() => Now;

    public void Advance(TimeSpan duration) => Now += duration;
}
