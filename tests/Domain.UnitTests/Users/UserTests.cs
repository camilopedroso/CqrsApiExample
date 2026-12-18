using CqrsApiExample.Domain.Common.DomainErrors;
using CqrsApiExample.Domain.UserAggregate;
using CqrsApiExample.Domain.UserAggregate.Events;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;
using FluentAssertions;

namespace CqrsApiExample.Domain.UnitTests.Users;

public class UserTests
{
    [Fact]
    [Trait("Category", "Domain")]
    public void Create_Should_Return_User_With_Normalized_Values()
    {
        // Act
        var result = User.Create("  John ", " Doe ", " John@Doe.COM ", "hashed-password");

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.Id.Should().NotBeEmpty();
        result.Value.Name.Value.Should().Be("John");
        result.Value.Surname.Value.Should().Be("Doe");
        result.Value.Email.Value.Should().Be("john@doe.com");
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Create_Should_Raise_UserCreatedDomainEvent()
    {
        // Act
        var user = User.Create("John", "Doe", "John@Doe.com", "hashed-password").Value;

        // Assert
        user.GetDomainEvents().Should().ContainSingle().Which.Should().Be(
            new UserCreatedDomainEvent(user.Id, "John", "Doe", "john@doe.com"));
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void ClearDomainEvents_Should_Remove_Raised_Events()
    {
        // Arrange
        var user = User.Create("John", "Doe", "john@doe.com", "hashed-password").Value;

        // Act
        user.ClearDomainEvents();

        // Assert
        user.GetDomainEvents().Should().BeEmpty();
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Create_Should_Return_All_Errors_When_Values_Are_Invalid()
    {
        // Act
        var result = User.Create(" ", new string('a', Surname.MaxLength + 1), "", "hashed-password");

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Should().BeEquivalentTo([Errors.Users.InvalidName,
                                               Errors.Users.InvalidSurname,
                                               Errors.Users.InvalidEmail]);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Users_With_Same_Data_But_Different_Ids_Should_Not_Be_Equal()
    {
        // Arrange
        var user = User.Create("John", "Doe", "john@doe.com", "hashed-password").Value;
        var otherUser = User.Create("John", "Doe", "john@doe.com", "hashed-password").Value;

        // Assert
        user.Should().NotBe(otherUser);
        (user == otherUser).Should().BeFalse();
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void ChangeName_Should_Replace_Name_And_Surname_Trimmed()
    {
        // Arrange
        var user = User.Create("John", "Doe", "john@doe.com", "hashed-password").Value;

        // Act
        var result = user.ChangeName("  Johnny ", " Smith  ");

        // Assert
        result.IsError.Should().BeFalse();
        user.Name.Value.Should().Be("Johnny");
        user.Surname.Value.Should().Be("Smith");
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void ChangeName_Should_Return_All_Errors_And_Change_Nothing()
    {
        // Arrange
        var user = User.Create("John", "Doe", "john@doe.com", "hashed-password").Value;

        // Act: o nome é válido, o sobrenome não
        var result = user.ChangeName("Johnny", " ");
        var both = user.ChangeName("", new string('a', Surname.MaxLength + 1));

        // Assert: um erro em qualquer campo não muda nenhum dos dois
        result.Errors.Should().ContainSingle().Which.Should().Be(Errors.Users.InvalidSurname);
        both.Errors.Should().Equal(Errors.Users.InvalidName, Errors.Users.InvalidSurname);
        user.Name.Value.Should().Be("John");
        user.Surname.Value.Should().Be("Doe");
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Restore_Should_Keep_The_Stored_Values_Without_Raising_Events()
    {
        // Arrange
        var id = Guid.CreateVersion7();
        var name = Name.Create("John").Value;
        var surname = Surname.Create("Doe").Value;
        var email = Email.Create("john@doe.com").Value;

        // Act
        var user = User.Restore(id, name, surname, email, "stored-hash", UserRole.Admin);

        // Assert: o Id é o gravado, e nenhum evento sai de uma leitura
        user.Id.Should().Be(id);
        user.Name.Should().Be(name);
        user.Surname.Should().Be(surname);
        user.Email.Should().Be(email);
        user.PasswordHash.Should().Be("stored-hash");
        user.Role.Should().Be(UserRole.Admin);
        user.GetDomainEvents().Should().BeEmpty();
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Restore_Should_Throw_When_The_Id_Is_Empty()
    {
        // Arrange
        var name = Name.Create("John").Value;
        var surname = Surname.Create("Doe").Value;
        var email = Email.Create("john@doe.com").Value;

        // Act
        var act = () => User.Restore(Guid.Empty, name, surname, email, "stored-hash", UserRole.Member);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void User_Should_Be_Equal_To_Itself()
    {
        // Arrange
        var user = User.Create("John", "Doe", "john@doe.com", "hashed-password").Value;
        var sameUser = user;

        // Assert
        (user == sameUser).Should().BeTrue();
        user.GetHashCode().Should().Be(user.Id.GetHashCode());
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Create_Should_Keep_The_Password_Hash_Out_Of_The_Event()
    {
        // Act
        var user = User.Create("John", "Doe", "john@doe.com", "hashed-password").Value;

        // Assert
        user.PasswordHash.Should().Be("hashed-password");
        user.GetDomainEvents().Single().Should().BeOfType<UserCreatedDomainEvent>()
            .Which.GetType().GetProperties().Select(property => property.Name)
            .Should().NotContain(name => name.Contains("Password"));
    }

    [Theory]
    [Trait("Category", "Domain")]
    [InlineData("")]
    [InlineData("  ")]
    public void Create_Should_Throw_When_The_Password_Hash_Is_Missing(string passwordHash)
    {
        // Act: um hash ausente é um bug de quem chama, não uma entrada inválida
        var act = () => User.Create("John", "Doe", "john@doe.com", passwordHash);

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName("passwordHash");
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Create_Should_Make_A_Member_And_GrantAdmin_Should_Promote_It()
    {
        // Arrange
        var user = User.Create("John", "Doe", "john@doe.com", "hashed-password").Value;

        // Assert: ninguém se cadastra como administrador
        user.Role.Should().Be(UserRole.Member);

        // Act
        user.GrantAdmin();

        // Assert
        user.Role.Should().Be(UserRole.Admin);
    }
}
