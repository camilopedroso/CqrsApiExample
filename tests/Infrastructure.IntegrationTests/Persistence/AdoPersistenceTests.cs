using CqrsApiExample.Application.Auth;
using CqrsApiExample.Application.Common.Exceptions;
using CqrsApiExample.Application.Users;
using CqrsApiExample.Domain.UserAggregate;
using CqrsApiExample.Domain.UserAggregate.Events;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;
using CqrsApiExample.Infrastructure.Outbox;
using CqrsApiExample.Infrastructure.Persistence.Ado;
using CqrsApiExample.Infrastructure.Persistence.Queries;
using CqrsApiExample.Tests.Shared;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CqrsApiExample.Infrastructure.IntegrationTests.Persistence;

/// <summary>O provider ADO.NET enviando cada unit of work como um único comando em lote (o padrão).</summary>
[Collection(SqlServerCollection.Name)]
public sealed class AdoPersistenceTests(SqlServerFixture sqlServer)
    : AdoPersistenceContract(sqlServer, AdoWriteMode.Batched);

/// <summary>O provider ADO.NET enviando um comando por instrução, numa transação no cliente.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class AdoCommandPerStatementPersistenceTests(SqlServerFixture sqlServer)
    : AdoPersistenceContract(sqlServer, AdoWriteMode.CommandPerStatement);

/// <summary>
///     O provider ADO.NET contra um SQL Server real, com os mesmos cenários do
///     <see cref="PersistenceTests"/>. As linhas são lidas de volta pelo EF Core (e
///     vice-versa), o que prova que os dois providers concordam sobre o schema.
///     Roda uma vez por <see cref="AdoWriteMode"/>.
/// </summary>
public abstract class AdoPersistenceContract : IAsyncLifetime
{
    // As buscas por email recebem um Email, que já vem normalizado.
    private static readonly Email JohnEmail = Email.Create("john@doe.com").Value;
    private static readonly Email JaneEmail = Email.Create("jane@doe.com").Value;

    private readonly TestDatabase _database;
    private readonly AdoWriteMode _mode;

    // private protected: o AdoWriteMode é interno da infraestrutura.
    private protected AdoPersistenceContract(SqlServerFixture sqlServer, AdoWriteMode mode)
    {
        _database = new TestDatabase(sqlServer);
        _mode = mode;
    }

    public Task InitializeAsync() => _database.CreateAsync();

    public Task DisposeAsync() => _database.DeleteAsync();

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task SaveChanges_Should_Persist_User_And_Fill_CreatedAt()
    {
        // Arrange
        var user = User.Create("John", "Doe", "john@doe.com", "hashed-password").Value;
        var ado = _database.CreateAdoScope(_mode);
        ado.Repository.Add(user);

        // Act
        await ado.UnitOfWork.SaveChangesAsync(default);

        // Assert: a auditoria fica no data model, não no agregado
        await using var readContext = _database.CreateContext();
        var saved = await readContext.Users.SingleAsync(u => u.Id == user.Id);
        saved.Name.Should().Be("John");
        saved.Surname.Should().Be("Doe");
        saved.Email.Should().Be("john@doe.com");
        saved.CreatedAt.Should().Be(TestDatabase.Start.UtcDateTime);
        saved.ModifiedAt.Should().BeNull();
        saved.CreatedBy.Should().BeNull("nobody was signed in");
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task SaveChanges_Should_Record_Who_Created_The_User_Like_EF_Core()
    {
        // Arrange
        var adminId = Guid.NewGuid();
        _database.CurrentUser.Id = adminId;
        var user = User.Create("John", "Doe", "john@doe.com", "hashed-password").Value;

        // Act
        await AddUserAsync(user);

        // Assert: lido de volta pelo EF, então os dois providers concordam sobre a coluna
        await using var readContext = _database.CreateContext();
        var saved = await readContext.Users.SingleAsync(u => u.Id == user.Id);
        saved.CreatedBy.Should().Be(adminId);
        saved.ModifiedBy.Should().BeNull();
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task SaveChanges_Should_Do_Nothing_When_Nothing_Was_Added()
    {
        // Act
        await _database.CreateAdoScope(_mode).UnitOfWork.SaveChangesAsync(default);

        // Assert
        await using var readContext = _database.CreateContext();
        (await readContext.Users.CountAsync()).Should().Be(0);
        (await readContext.OutboxMessages.CountAsync()).Should().Be(0);
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task SaveChanges_Should_Persist_Several_Users_And_Their_Events_Together()
    {
        // Arrange: dois agregados numa unit of work, então os nomes dos parâmetros não podem colidir
        var john = User.Create("John", "Doe", "john@doe.com", "hashed-password").Value;
        var jane = User.Create("Jane", "Doe", "jane@doe.com", "hashed-password").Value;
        var ado = _database.CreateAdoScope(_mode);
        ado.Repository.Add(john);
        ado.Repository.Add(jane);

        // Act
        await ado.UnitOfWork.SaveChangesAsync(default);

        // Assert
        await using var readContext = _database.CreateContext();
        (await readContext.Users.Select(u => u.Email).ToListAsync())
            .Should().BeEquivalentTo("john@doe.com", "jane@doe.com");
        (await readContext.OutboxMessages.Select(m => m.Content).ToListAsync())
            .Select(content => OutboxSerializer.Deserialize(typeof(UserCreatedDomainEvent).FullName!, content))
            .Should().BeEquivalentTo([
                new UserCreatedDomainEvent(john.Id, "John", "Doe", "john@doe.com"),
                new UserCreatedDomainEvent(jane.Id, "Jane", "Doe", "jane@doe.com")
            ]);
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task SaveChanges_Should_Throw_UniqueConstraintViolation_When_Email_Is_Duplicated()
    {
        // Arrange
        await AddUserAsync(User.Create("John", "Doe", "john@doe.com", "hashed-password").Value);
        var ado = _database.CreateAdoScope(_mode);
        ado.Repository.Add(User.Create("Johnny", "Doe", "john@doe.com", "hashed-password").Value);

        // Act
        var act = () => ado.UnitOfWork.SaveChangesAsync(default);

        // Assert
        await act.Should().ThrowAsync<UniqueConstraintViolationException>();
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task ExistsByEmailAsync_Should_Find_Only_Saved_Emails()
    {
        // Arrange
        await AddUserAsync(User.Create("John", "Doe", "john@doe.com", "hashed-password").Value);
        var repository = _database.CreateAdoScope(_mode).Repository;

        // Act & Assert
        (await repository.ExistsByEmailAsync(JohnEmail, default)).Should().BeTrue();
        (await repository.ExistsByEmailAsync(JaneEmail, default)).Should().BeFalse();
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task UserQueries_Should_Return_Read_Models_Ordered_By_Creation()
    {
        // Arrange
        var first = User.Create("Zoe", "Doe", "zoe@doe.com", "hashed-password").Value;
        var second = User.Create("Adam", "Doe", "adam@doe.com", "hashed-password").Value;
        await AddUserAsync(first);
        _database.Clock.Advance(TimeSpan.FromMinutes(1));
        await AddUserAsync(second);
        var queries = _database.CreateAdoScope(_mode).Queries;

        // Act
        var all = await queries.GetPageAsync(1, 20, default);
        var byId = await queries.GetByIdAsync(second.Id, default);
        var missing = await queries.GetByIdAsync(Guid.NewGuid(), default);

        // Assert
        all.Items.Should().Equal(UserDto.From(first), UserDto.From(second));
        all.TotalCount.Should().Be(2);
        byId.Should().Be(UserDto.From(second));
        missing.Should().BeNull();
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task UserQueries_Should_Return_The_Same_As_The_EF_Core_Queries()
    {
        // Arrange
        await AddUserAsync(User.Create("Zoe", "Doe", "zoe@doe.com", "hashed-password").Value);
        _database.Clock.Advance(TimeSpan.FromMinutes(1));
        await AddUserAsync(User.Create("Adam", "Doe", "adam@doe.com", "hashed-password").Value);
        await using var context = _database.CreateContext();

        // Act
        var fromAdo = await _database.CreateAdoScope(_mode).Queries.GetPageAsync(1, 20, default);
        var fromEfCore = await new UserQueries(context).GetPageAsync(1, 20, default);

        // Assert
        fromAdo.Should().BeEquivalentTo(fromEfCore, options => options.WithStrictOrdering());
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task GetPageAsync_Should_Page_Like_EF_Core()
    {
        // Arrange: cinco usuários, dois deles criados no mesmo instante (o Id desempata)
        for (var i = 0; i < 5; i++)
        {
            await AddUserAsync(User.Create("User", $"{i}", $"user{i}@doe.com", "hashed-password").Value);
            if (i != 2)
            {
                _database.Clock.Advance(TimeSpan.FromMinutes(1));
            }
        }

        await using var context = _database.CreateContext();
        var ado = _database.CreateAdoScope(_mode).Queries;
        var efCore = new UserQueries(context);

        // Act & Assert: as mesmas páginas nos dois, cada usuário exatamente uma vez, e uma página vazia depois do fim
        List<Guid> seen = [];
        for (var page = 1; page <= 4; page++)
        {
            var fromAdo = await ado.GetPageAsync(page, 2, default);
            var fromEfCore = await efCore.GetPageAsync(page, 2, default);
            fromAdo.Should().BeEquivalentTo(fromEfCore, options => options.WithStrictOrdering());
            fromAdo.TotalCount.Should().Be(5);
            fromAdo.TotalPages.Should().Be(3);
            seen.AddRange(fromAdo.Items.Select(user => user.Id));
        }

        seen.Should().HaveCount(5).And.OnlyHaveUniqueItems();
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task GetByIdAsync_Should_Load_The_Aggregate_Like_EF_Core()
    {
        // Arrange: inserido pela unit of work do ADO.NET
        var user = User.Create("John", "Doe", "john@doe.com", "stored-hash").Value;
        user.GrantAdmin();
        await AddUserAsync(user);
        await using var context = _database.CreateContext();
        var repository = _database.CreateAdoScope(_mode).Repository;

        // Act
        var fromAdo = await repository.GetByIdAsync(user.Id, default);
        var fromEfCore = await _database.CreateEfScope(context).Repository.GetByIdAsync(user.Id, default);
        var missing = await repository.GetByIdAsync(Guid.NewGuid(), default);

        // Assert: os dois providers remontam o mesmo agregado, sem eventos
        fromAdo.Should().Be(user);
        fromAdo!.Name.Should().Be(fromEfCore!.Name);
        fromAdo.Surname.Should().Be(fromEfCore.Surname);
        fromAdo.Email.Should().Be(fromEfCore.Email);
        fromAdo.PasswordHash.Should().Be("stored-hash");
        fromAdo.Role.Should().Be(UserRole.Admin);
        fromAdo.GetDomainEvents().Should().BeEmpty();
        missing.Should().BeNull();
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task SaveChanges_Should_Update_A_Loaded_User_That_Changed_Like_EF_Core()
    {
        // Arrange: criado no início, por um anônimo
        var user = User.Create("John", "Doe", "john@doe.com", "hashed-password").Value;
        await AddUserAsync(user);
        var adminId = Guid.NewGuid();
        _database.Clock.Advance(TimeSpan.FromMinutes(1));
        _database.CurrentUser.Id = adminId;

        var ado = _database.CreateAdoScope(_mode);
        var loaded = await ado.Repository.GetByIdAsync(user.Id, default);
        loaded!.GrantAdmin();

        // Act: nenhum Update, só a confirmação
        await ado.UnitOfWork.SaveChangesAsync(default);

        // Assert: o papel mudou, a criação ficou intacta e a alteração foi auditada
        await using var readContext = _database.CreateContext();
        var saved = await readContext.Users.SingleAsync(u => u.Id == user.Id);
        saved.Role.Should().Be(UserRole.Admin);
        saved.CreatedAt.Should().Be(TestDatabase.Start.UtcDateTime);
        saved.CreatedBy.Should().BeNull();
        saved.ModifiedAt.Should().Be(_database.Clock.Now.UtcDateTime);
        saved.ModifiedBy.Should().Be(adminId);
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task SaveChanges_Should_Not_Write_A_Loaded_User_That_Did_Not_Change()
    {
        // Arrange
        var user = User.Create("John", "Doe", "john@doe.com", "hashed-password").Value;
        await AddUserAsync(user);
        _database.Clock.Advance(TimeSpan.FromMinutes(1));

        var ado = _database.CreateAdoScope(_mode);
        await ado.Repository.GetByIdAsync(user.Id, default);

        // Act
        await ado.UnitOfWork.SaveChangesAsync(default);

        // Assert: sem UPDATE, então ModifiedAt continua vazio
        await using var readContext = _database.CreateContext();
        var saved = await readContext.Users.SingleAsync(u => u.Id == user.Id);
        saved.ModifiedAt.Should().BeNull();
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task GetByIdAsync_Should_Return_The_Same_Instance_Within_A_Scope()
    {
        // Arrange
        var user = User.Create("John", "Doe", "john@doe.com", "hashed-password").Value;
        await AddUserAsync(user);
        var repository = _database.CreateAdoScope(_mode).Repository;

        // Act
        var first = await repository.GetByIdAsync(user.Id, default);
        var second = await repository.GetByIdAsync(user.Id, default);

        // Assert: o mesmo objeto, não duas cópias do mesmo usuário
        second.Should().BeSameAs(first);
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task GetCredentialsByEmailAsync_Should_Return_The_Stored_Hash_And_Role_Like_EF_Core()
    {
        // Arrange: inserido pela unit of work do ADO.NET, então a coluna do hash também é gravada por SQL escrito à mão
        var user = User.Create("John", "Doe", "john@doe.com", "stored-hash").Value;
        user.GrantAdmin();
        await AddUserAsync(user);
        await using var context = _database.CreateContext();

        // Act
        var fromAdo = await _database.CreateAdoScope(_mode).Queries.GetCredentialsByEmailAsync(JohnEmail, default);
        var fromEfCore = await new UserQueries(context).GetCredentialsByEmailAsync(JohnEmail, default);
        var missing = await _database.CreateAdoScope(_mode).Queries.GetCredentialsByEmailAsync(JaneEmail, default);

        // Assert
        fromAdo.Should().Be(new UserCredentialsDto(user.Id, "stored-hash", UserRole.Admin));
        fromEfCore.Should().Be(fromAdo);
        missing.Should().BeNull();
    }

    [Fact]
    [Trait("Category", "Outbox")]
    public async Task SaveChanges_Should_Store_Domain_Events_In_The_Outbox_With_The_Changes()
    {
        // Arrange
        var user = User.Create("John", "Doe", "john@doe.com", "hashed-password").Value;

        // Act
        await AddUserAsync(user);

        // Assert
        await using var readContext = _database.CreateContext();
        var message = await readContext.OutboxMessages.SingleAsync();
        message.Type.Should().Be(typeof(UserCreatedDomainEvent).FullName);
        OutboxSerializer.Deserialize(message.Type, message.Content)
                        .Should().Be(new UserCreatedDomainEvent(user.Id, "John", "Doe", "john@doe.com"));
        message.OccurredAt.Should().Be(TestDatabase.Start.UtcDateTime);
        message.NextAttemptAt.Should().Be(TestDatabase.Start.UtcDateTime);
        message.ProcessedAt.Should().BeNull();
        message.LockedUntil.Should().BeNull();
        message.Attempts.Should().Be(0);
        user.GetDomainEvents().Should().BeEmpty();
    }

    [Fact]
    [Trait("Category", "Outbox")]
    public async Task SaveChanges_Should_Not_Store_Domain_Events_When_The_Save_Fails()
    {
        // Arrange
        await AddUserAsync(User.Create("John", "Doe", "john@doe.com", "hashed-password").Value);
        var rejected = User.Create("Johnny", "Doe", "john@doe.com", "hashed-password").Value;
        var ado = _database.CreateAdoScope(_mode);
        ado.Repository.Add(rejected);

        // Act
        var act = () => ado.UnitOfWork.SaveChangesAsync(default);

        // Assert: a transação foi desfeita, evento incluído (no modo em lote, isso é
        // trabalho do XACT_ABORT); o agregado mantém o seu evento
        await act.Should().ThrowAsync<UniqueConstraintViolationException>();
        await using var readContext = _database.CreateContext();
        (await readContext.OutboxMessages.CountAsync()).Should().Be(1);
        (await readContext.Users.CountAsync()).Should().Be(1);
        rejected.GetDomainEvents().Should().ContainSingle();
    }

    private async Task AddUserAsync(User user)
    {
        var ado = _database.CreateAdoScope(_mode);
        ado.Repository.Add(user);
        await ado.UnitOfWork.SaveChangesAsync(default);
    }
}
