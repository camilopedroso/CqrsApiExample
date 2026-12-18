using CqrsApiExample.Domain.Common.DomainErrors;
using CqrsApiExample.Domain.UserAggregate;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;
using FluentAssertions;

namespace CqrsApiExample.Domain.UnitTests.Users;

public class EmailTests
{
    [Fact]
    [Trait("Category", "Domain")]
    public void Create_Should_Trim_And_Lowercase()
    {
        // Act
        var result = Email.Create("  John@Doe.COM ");

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.Value.Should().Be("john@doe.com");
    }

    [Theory]
    [Trait("Category", "Domain")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_Should_Reject_Empty_Email(string? value)
    {
        // Act
        var result = Email.Create(value);

        // Assert
        result.Errors.Should().ContainSingle()
              .Which.Should().Be(Errors.Users.InvalidEmail);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Create_Should_Measure_The_Length_After_Trimming()
    {
        // Arrange: o máximo exato, com espaços em volta
        var atMaximum = new string('a', Email.MaxLength);
        var padded = $"  {atMaximum}  ";
        var tooLong = new string('a', Email.MaxLength + 1);

        // Act
        var accepted = Email.Create(padded);
        var rejected = Email.Create(tooLong);

        // Assert
        accepted.IsError.Should().BeFalse();
        rejected.Errors.Should().ContainSingle()
                .Which.Should().Be(Errors.Users.InvalidEmail);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Emails_With_The_Same_Normalized_Value_Should_Be_Equal()
    {
        // Act
        var first = Email.Create("John@Doe.com").Value;
        var second = Email.Create(" john@doe.COM").Value;

        // Assert
        first.Should().Be(second);
        (first == second).Should().BeTrue();
        first.GetHashCode().Should().Be(second.GetHashCode());
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void User_Should_Store_The_Same_Email_That_Create_Returns()
    {
        // Act
        var user = User.Create("John", "Doe", "  John@Doe.COM ", "hash").Value;
        var email = Email.Create("  John@Doe.COM ").Value;

        // Assert: a busca do login monta o Email do mesmo jeito
        user.Email.Should().Be(email);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void ToString_Should_Return_The_Address()
    {
        // Act
        var email = Email.Create("john@doe.com").Value;

        // Assert
        email.ToString().Should().Be("john@doe.com");
    }
}
