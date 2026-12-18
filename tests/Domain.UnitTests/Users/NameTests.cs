using CqrsApiExample.Domain.Common.DomainErrors;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;
using FluentAssertions;

namespace CqrsApiExample.Domain.UnitTests.Users;

public class NameTests
{
    [Fact]
    [Trait("Category", "Domain")]
    public void Create_Should_Trim_The_Value()
    {
        // Act
        var result = Name.Create("  John ");

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.Value.Should().Be("John");
    }

    [Theory]
    [Trait("Category", "Domain")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_Should_Reject_Empty_Name(string? value)
    {
        // Act
        var result = Name.Create(value);

        // Assert
        result.Errors.Should().ContainSingle()
              .Which.Should().Be(Errors.Users.InvalidName);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Create_Should_Measure_The_Length_After_Trimming()
    {
        // Arrange: o máximo exato, com espaços em volta
        var atMaximum = new string('a', Name.MaxLength);
        var padded = $"  {atMaximum}  ";
        var tooLong = new string('a', Name.MaxLength + 1);

        // Act
        var accepted = Name.Create(padded);
        var rejected = Name.Create(tooLong);

        // Assert
        accepted.IsError.Should().BeFalse();
        rejected.Errors.Should().ContainSingle()
                .Which.Should().Be(Errors.Users.InvalidName);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Names_With_The_Same_Trimmed_Value_Should_Be_Equal()
    {
        // Act
        var first = Name.Create("John").Value;
        var second = Name.Create(" John ").Value;

        // Assert
        first.Should().Be(second);
        first.ToString().Should().Be("John");
    }
}
