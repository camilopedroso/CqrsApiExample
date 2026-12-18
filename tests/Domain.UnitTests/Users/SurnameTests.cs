using CqrsApiExample.Domain.Common.DomainErrors;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;
using FluentAssertions;

namespace CqrsApiExample.Domain.UnitTests.Users;

public class SurnameTests
{
    [Fact]
    [Trait("Category", "Domain")]
    public void Create_Should_Trim_The_Value()
    {
        // Act
        var result = Surname.Create("  Doe ");

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.Value.Should().Be("Doe");
    }

    [Theory]
    [Trait("Category", "Domain")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_Should_Reject_Empty_Surname(string? value)
    {
        // Act
        var result = Surname.Create(value);

        // Assert
        result.Errors.Should().ContainSingle()
              .Which.Should().Be(Errors.Users.InvalidSurname);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Create_Should_Measure_The_Length_After_Trimming()
    {
        // Arrange: o máximo exato, com espaços em volta
        var atMaximum = new string('a', Surname.MaxLength);
        var padded = $"  {atMaximum}  ";
        var tooLong = new string('a', Surname.MaxLength + 1);

        // Act
        var accepted = Surname.Create(padded);
        var rejected = Surname.Create(tooLong);

        // Assert
        accepted.IsError.Should().BeFalse();
        rejected.Errors.Should().ContainSingle()
                .Which.Should().Be(Errors.Users.InvalidSurname);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Surnames_With_The_Same_Trimmed_Value_Should_Be_Equal()
    {
        // Act
        var first = Surname.Create("Doe").Value;
        var second = Surname.Create(" Doe ").Value;

        // Assert
        first.Should().Be(second);
        first.ToString().Should().Be("Doe");
    }
}
