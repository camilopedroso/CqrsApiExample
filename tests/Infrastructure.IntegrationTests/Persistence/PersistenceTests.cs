using CqrsApiExample.Application.Common.Exceptions;
using CqrsApiExample.Application.Users;
using CqrsApiExample.Domain.UserAggregate;
using CqrsApiExample.Domain.UserAggregate.Events;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;
using CqrsApiExample.Infrastructure.Outbox;
using CqrsApiExample.Infrastructure.Persistence.DataModels;
using CqrsApiExample.Infrastructure.Persistence.Queries;
using CqrsApiExample.Tests.Shared;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CqrsApiExample.Infrastructure.IntegrationTests.Persistence;

/// <summary>
///     Roda contra um SQL Server real (Testcontainers) com as migrations
///     aplicadas, então o mapeamento, o índice único e os interceptors são todos exercitados.
///     Cada teste recebe o próprio banco.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class PersistenceTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    // As buscas por email recebem um Email, que já vem normalizado.
    private static readonly Email JohnEmail = Email.Create("john@doe.com").Value;
    private static readonly Email JaneEmail = Email.Create("jane@doe.com").Value;

    private readonly TestDatabase _database = new(sqlServer);

    public Task InitializeAsync() => _database.CreateAsync();

    public Task DisposeAsync() => _database.DeleteAsync();

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task SaveChanges_Should_Persist_User_And_Fill_CreatedAt()
    {
        // Arrange
        var user = User.Create("John", "Doe", "john@doe.com", "hashed-password").Value;
        await using (var context = _database.CreateContext())
        {
            var ef = _database.CreateEfScope(context);
            ef.Repository.Add(user);

            // Act
            await ef.UnitOfWork.SaveChangesAsync(default);
        }

        // Assert
        await using var readContext = _database.CreateContext();
        var saved = await readContext.Users.SingleAsync(u => u.Id == user.Id);
        saved.Email.Should().Be("john@doe.com");
        saved.PasswordHash.Should().Be("hashed-password");
        saved.CreatedAt.Should().Be(TestDatabase.Start.UtcDateTime);
        saved.ModifiedAt.Should().BeNull();
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task SaveChanges_Should_Record_Who_Created_The_User()
    {
        // Arrange: uma gravação com alguém autenticado, outra anônima (um autocadastro)
        var adminId = Guid.NewGuid();
        var byAdmin = User.Create("John", "Doe", "john@doe.com", "hashed-password").Value;
        var anonymous = User.Create("Jane", "Doe", "jane@doe.com", "hashed-password").Value;

        // Act
        _database.CurrentUser.Id = adminId;
        await SaveAsync(byAdmin);
        _database.CurrentUser.Id = null;
        await SaveAsync(anonymous);

        // Assert
        await using var readContext = _database.CreateContext();
        (await readContext.Users.SingleAsync(u => u.Id == byAdmin.Id)).CreatedBy.Should().Be(adminId);
        (await readContext.Users.SingleAsync(u => u.Id == anonymous.Id)).CreatedBy.Should().BeNull();
        (await readContext.Users.SingleAsync(u => u.Id == byAdmin.Id)).ModifiedBy.Should().BeNull();

        async Task SaveAsync(User user)
        {
            await using var context = _database.CreateContext();
            var ef = _database.CreateEfScope(context);
            ef.Repository.Add(user);
            await ef.UnitOfWork.SaveChangesAsync(default);
        }
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task SaveChanges_Should_Throw_UniqueConstraintViolation_When_Email_Is_Duplicated()
    {
        // Arrange
        await AddUserAsync(User.Create("John", "Doe", "john@doe.com", "hashed-password").Value);

        await using var otherContext = _database.CreateContext();
        var ef = _database.CreateEfScope(otherContext);
        ef.Repository.Add(User.Create("Johnny", "Doe", "john@doe.com", "hashed-password").Value);

        // Act
        var act = () => ef.UnitOfWork.SaveChangesAsync(default);

        // Assert
        await act.Should().ThrowAsync<UniqueConstraintViolationException>();
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task ExistsByEmailAsync_Should_Find_Only_Saved_Emails()
    {
        // Arrange
        await AddUserAsync(User.Create("John", "Doe", "john@doe.com", "hashed-password").Value);
        await using var context = _database.CreateContext();
        var repository = _database.CreateEfScope(context).Repository;

        // Act & Assert
        (await repository.ExistsByEmailAsync(JohnEmail, default)).Should().BeTrue();
        (await repository.ExistsByEmailAsync(JaneEmail, default)).Should().BeFalse();
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task DataModelMapper_Should_Restore_The_Saved_User()
    {
        // Arrange: um admin gravado, com o email normalizado
        var user = User.Create("John", "Doe", " John@Doe.COM ", "hashed-password").Value;
        user.GrantAdmin();
        await AddUserAsync(user);
        await using var context = _database.CreateContext();
        var saved = await context.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id);

        // Act
        var restored = DataModelMapper.ToAggregate(saved);

        // Assert: o mesmo usuário (mesmo Id), com os mesmos valores, sem eventos
        restored.Should().Be(user);
        restored.Name.Should().Be(user.Name);
        restored.Surname.Should().Be(user.Surname);
        restored.Email.Should().Be(user.Email);
        restored.PasswordHash.Should().Be("hashed-password");
        restored.Role.Should().Be(UserRole.Admin);
        restored.GetDomainEvents().Should().BeEmpty();
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task GetByIdAsync_Should_Load_The_Aggregate_Or_Null()
    {
        // Arrange
        var user = User.Create("John", "Doe", "john@doe.com", "hashed-password").Value;
        user.GrantAdmin();
        await AddUserAsync(user);
        await using var context = _database.CreateContext();
        var repository = _database.CreateEfScope(context).Repository;

        // Act
        var loaded = await repository.GetByIdAsync(user.Id, default);
        var missing = await repository.GetByIdAsync(Guid.NewGuid(), default);

        // Assert: o agregado remontado, sem eventos (carregar não reenvia nada)
        loaded.Should().Be(user);
        loaded!.Email.Should().Be(JohnEmail);
        loaded.Role.Should().Be(UserRole.Admin);
        loaded.GetDomainEvents().Should().BeEmpty();
        missing.Should().BeNull();
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task SaveChanges_Should_Update_A_Loaded_User_That_Changed()
    {
        // Arrange: criado no início, por um anônimo
        var user = User.Create("John", "Doe", "john@doe.com", "hashed-password").Value;
        await AddUserAsync(user);
        var adminId = Guid.NewGuid();
        _database.Clock.Advance(TimeSpan.FromMinutes(1));
        _database.CurrentUser.Id = adminId;

        await using (var context = _database.CreateContext())
        {
            var ef = _database.CreateEfScope(context);
            var loaded = await ef.Repository.GetByIdAsync(user.Id, default);
            loaded!.GrantAdmin();

            // Act: nenhum Update, só a confirmação
            await ef.UnitOfWork.SaveChangesAsync(default);
        }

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

        await using (var context = _database.CreateContext())
        {
            var ef = _database.CreateEfScope(context);
            await ef.Repository.GetByIdAsync(user.Id, default);

            // Act
            await ef.UnitOfWork.SaveChangesAsync(default);
        }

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
        await using var context = _database.CreateContext();
        var repository = _database.CreateEfScope(context).Repository;

        // Act
        var first = await repository.GetByIdAsync(user.Id, default);
        var second = await repository.GetByIdAsync(user.Id, default);

        // Assert: o mesmo objeto, não duas cópias do mesmo usuário
        second.Should().BeSameAs(first);
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task UserQueries_Should_Return_Read_Models_Ordered_By_Creation_Without_Tracking()
    {
        // Arrange
        var first = User.Create("Zoe", "Doe", "zoe@doe.com", "hashed-password").Value;
        var second = User.Create("Adam", "Doe", "adam@doe.com", "hashed-password").Value;
        await AddUserAsync(first);
        _database.Clock.Advance(TimeSpan.FromMinutes(1));
        await AddUserAsync(second);

        await using var readContext = _database.CreateContext();
        var queries = new UserQueries(readContext);

        // Act
        var all = await queries.GetPageAsync(1, 20, default);
        var byId = await queries.GetByIdAsync(second.Id, default);
        var missing = await queries.GetByIdAsync(Guid.NewGuid(), default);

        // Assert
        all.Items.Should().Equal(UserDto.From(first), UserDto.From(second));
        all.TotalCount.Should().Be(2);
        byId.Should().Be(UserDto.From(second));
        missing.Should().BeNull();
        readContext.ChangeTracker.Entries().Should().BeEmpty();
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
        message.Attempts.Should().Be(0);
        user.GetDomainEvents().Should().BeEmpty();
    }

    [Fact]
    [Trait("Category", "Outbox")]
    public async Task SaveChanges_Should_Not_Store_Domain_Events_When_The_Save_Fails()
    {
        // Arrange
        await AddUserAsync(User.Create("John", "Doe", "john@doe.com", "hashed-password").Value);

        await using var otherContext = _database.CreateContext();
        var ef = _database.CreateEfScope(otherContext);
        ef.Repository.Add(User.Create("Johnny", "Doe", "john@doe.com", "hashed-password").Value);

        // Act
        var act = () => ef.UnitOfWork.SaveChangesAsync(default);

        // Assert: o evento do usuário rejeitado foi desfeito junto com ele
        await act.Should().ThrowAsync<UniqueConstraintViolationException>();
        await using var readContext = _database.CreateContext();
        (await readContext.OutboxMessages.CountAsync()).Should().Be(1);
    }

    private async Task AddUserAsync(User user)
    {
        await using var context = _database.CreateContext();
        var ef = _database.CreateEfScope(context);
        ef.Repository.Add(user);
        await ef.UnitOfWork.SaveChangesAsync(default);
    }
}
