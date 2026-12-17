using CqrsApiExample.Application.Common.Features;
using CqrsApiExample.Application.Common.Interfaces.Notifications;
using CqrsApiExample.Application.Users.Events;
using CqrsApiExample.Domain.UserAggregate.Events;
using Microsoft.FeatureManagement;
using Moq;

namespace CqrsApiExample.Application.UnitTests.Events;

public class SendWelcomeEmailWhenUserCreatedTests
{
    private readonly Mock<IEmailSender> _emailSender = new();
    private readonly Mock<IFeatureManager> _featureManager = new();

    private static readonly UserCreatedDomainEvent UserCreated =
        new(Guid.NewGuid(), "Jane", "Doe", "jane.doe@example.com");

    [Fact]
    [Trait("Category", "Events")]
    public async Task Handle_Should_Send_The_Email_When_The_Flag_Is_On()
    {
        // Arrange
        SetWelcomeEmailFlag(true);
        var handler = CreateHandler();

        // Act
        await handler.Handle(UserCreated, CancellationToken.None);

        // Assert
        _emailSender.Verify(
            sender => sender.SendAsync(UserCreated.Email,
                                       It.IsAny<string>(),
                                       It.IsAny<string>(),
                                       It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    [Trait("Category", "Events")]
    public async Task Handle_Should_Not_Send_The_Email_When_The_Flag_Is_Off()
    {
        // Arrange
        SetWelcomeEmailFlag(false);
        var handler = CreateHandler();

        // Act
        await handler.Handle(UserCreated, CancellationToken.None);

        // Assert
        _emailSender.VerifyNoOtherCalls();
    }

    private void SetWelcomeEmailFlag(bool isEnabled)
    {
        _featureManager
            .Setup(manager => manager.IsEnabledAsync(
                FeatureFlags.WelcomeEmail,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(isEnabled);
    }

    private SendWelcomeEmailWhenUserCreated CreateHandler()
    {
        var handler = new SendWelcomeEmailWhenUserCreated(
            _emailSender.Object,
            _featureManager.Object);

        return handler;
    }
}
