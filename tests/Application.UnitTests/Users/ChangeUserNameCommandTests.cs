using CqrsApiExample.Application.Common.Interfaces.Persistence;
using CqrsApiExample.Application.Users.Commands.ChangeUserName;
using CqrsApiExample.Domain.Common.DomainErrors;
using CqrsApiExample.Domain.UserAggregate;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;
using FluentAssertions;
using Moq;

namespace CqrsApiExample.Application.UnitTests.Users;

public class ChangeUserNameCommandTests
{
    private readonly Mock<IUserRepository> _userRepository = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly ChangeUserNameCommandHandler _handler;
    private readonly ChangeUserNameCommandValidator _validator = new();
    private readonly User _user = User.Create("John", "Doe", "john@doe.com", "hashed-password").Value;

    public ChangeUserNameCommandTests()
    {
        _handler = new ChangeUserNameCommandHandler(_userRepository.Object, _unitOfWork.Object);
        _userRepository.Setup(x => x.GetByIdAsync(_user.Id, It.IsAny<CancellationToken>()))
                       .ReturnsAsync(_user);
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Handle_Should_Change_The_Loaded_User_And_Save()
    {
        // Arrange
        var command = new ChangeUserNameCommand(_user.Id, " Johnny ", "Smith");

        // Act
        var result = await _handler.Handle(command, default);

        // Assert: a resposta traz o nome gravado, sem os espaços das pontas
        result.IsError.Should().BeFalse();
        result.Value.Name.Should().Be("Johnny");
        result.Value.Surname.Should().Be("Smith");
        _user.Name.Value.Should().Be("Johnny");
        _unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Handle_Should_Return_NotFound_When_The_User_Does_Not_Exist()
    {
        // Arrange: o mock devolve null para qualquer outro id
        var command = new ChangeUserNameCommand(Guid.NewGuid(), "Johnny", "Smith");

        // Act
        var result = await _handler.Handle(command, default);

        // Assert
        result.Errors.Should().ContainSingle().Which.Should().Be(Errors.Users.UserNotFound);
        _unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Handle_Should_Return_Domain_Errors_And_Not_Save()
    {
        // Arrange: o handler chamado direto, sem o validator na frente
        var command = new ChangeUserNameCommand(_user.Id, "", "Smith");

        // Act
        var result = await _handler.Handle(command, default);

        // Assert
        result.Errors.Should().ContainSingle().Which.Should().Be(Errors.Users.InvalidName);
        _user.Name.Value.Should().Be("John");
        _unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Category", "Command")]
    public void Validator_Should_Return_The_Domain_Codes()
    {
        // Arrange
        var tooLong = new string('a', Surname.MaxLength + 1);
        var command = new ChangeUserNameCommand(Guid.Empty, " ", tooLong);

        // Act
        var result = _validator.Validate(command);

        // Assert: um erro por campo, com os códigos do domínio
        result.Errors.Select(e => e.ErrorCode)
              .Should()
              .Equal(Errors.Users.InvalidId.Code,
                     Errors.Users.InvalidName.Code,
                     Errors.Users.InvalidSurname.Code);
    }
}
