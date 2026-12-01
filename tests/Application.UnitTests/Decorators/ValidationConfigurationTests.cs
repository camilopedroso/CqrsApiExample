using System.Globalization;
using CqrsApiExample.Application.Users.Commands.CreateUser;
using FluentAssertions;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace CqrsApiExample.Application.UnitTests.Decorators;

public class ValidationConfigurationTests
{
    [Fact]
    [Trait("Category", "Validator")]
    public void AddApplication_Should_Make_Default_Validation_Messages_Portuguese_Regardless_Of_Machine_Culture()
    {
        // Arrange: a rule without WithMessage, on a thread whose culture is English
        using var provider = new ServiceCollection().AddApplication().BuildServiceProvider();
        var validator = new InlineValidator<CreateUserCommand>();
        validator.RuleFor(x => x.Name).NotEmpty();
        var previousCulture = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");

        try
        {
            // Act
            var result = validator.Validate(new CreateUserCommand("", "Doe", "john@doe.com", "password123"));

            // Assert
            result.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be("'Name' deve ser informado.");
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousCulture;
        }
    }
}
