using BenchmarkDotNet.Attributes;
using CqrsApiExample.Domain.UserAggregate;
using CqrsApiExample.Infrastructure.Authentication;
using CqrsApiExample.Infrastructure.Persistence;
using CqrsApiExample.Infrastructure.Persistence.Ado;
using CqrsApiExample.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace CqrsApiExample.Persistence.Benchmarks;

/// <summary>
///     O que o <c>CreateUserCommandHandler</c> faz depois da validação: adiciona um usuário novo
///     e o confirma com a linha do outbox do <c>UserCreatedDomainEvent</c>, numa só
///     transação. Os dois lados pagam o mesmo custo de <see cref="User.Create"/>. O ADO.NET
///     roda nos dois <see cref="AdoWriteMode"/>s: um comando em lote (uma ida e
///     volta) ou um comando por instrução (BEGIN, dois INSERTs, COMMIT).
/// </summary>
public class WriteBenchmarks
{
    private DbContextOptions<ApplicationDbContext> _efCoreOptions = null!;
    private SqlConnectionFactory _connections = null!;

    [GlobalSetup]
    public void Setup()
    {
        var connectionString = BenchmarkDatabase.Current.WritesConnectionString;
        _efCoreOptions = BenchmarkDatabase.EfCoreOptions(connectionString);
        _connections = new SqlConnectionFactory(connectionString);
    }

    [Benchmark(Baseline = true, Description = "EFCore")]
    [BenchmarkCategory("Add + SaveChanges (user + outbox)")]
    public async Task CreateUser_EfCore()
    {
        await using var context = new ApplicationDbContext(_efCoreOptions);
        var changes = new AggregateChangeSet();
        new UserRepository(context, changes).Add(NewUser());
        await new UnitOfWork(context, changes, TimeProvider.System).SaveChangesAsync(CancellationToken.None);
    }

    [Benchmark(Description = "ADO.NET-batched")]
    [BenchmarkCategory("Add + SaveChanges (user + outbox)")]
    public Task CreateUser_Ado_Batched() => CreateUserWithAdoAsync(AdoWriteMode.Batched);

    [Benchmark(Description = "ADO.NET-per-command")]
    [BenchmarkCategory("Add + SaveChanges (user + outbox)")]
    public Task CreateUser_Ado_CommandPerStatement() => CreateUserWithAdoAsync(AdoWriteMode.CommandPerStatement);

    private async Task CreateUserWithAdoAsync(AdoWriteMode mode)
    {
        var changes = new AggregateChangeSet();
        new AdoUserRepository(_connections, changes).Add(NewUser());
        await new AdoUnitOfWork(_connections, changes, TimeProvider.System, new AnonymousCurrentUser(), mode).SaveChangesAsync(CancellationToken.None);
    }

    private static User NewUser() =>
        User.Create("Ana", "Silva", $"{Guid.NewGuid():N}@benchmark.com", "hashed-password").Value;
}
