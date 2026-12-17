using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace CqrsApiExample.Api.UnitTests;

/// <summary>
///     O <c>AddObservability</c> só liga o OpenTelemetry quando há uma
///     connection string do Application Insights.
/// </summary>
/// <remarks>
///     Os testes olham só os registros, sem resolver os providers: resolvê-los
///     criaria o exportador, que tentaria enviar telemetria ao endpoint falso.
/// </remarks>
public class ObservabilityTests
{
    // Formato de uma connection string real, com um endpoint que não existe.
    private const string FakeConnectionString =
        "InstrumentationKey=00000000-0000-0000-0000-000000000000;" +
        "IngestionEndpoint=https://localhost/";

    [Fact]
    [Trait("Category", "Observability")]
    public void AddObservability_Should_Register_Nothing_Without_A_Connection_String()
    {
        // Arrange
        ServiceCollection services = new();
        IConfiguration configs = BuildConfiguration(connectionString: null);

        // Act
        services.AddObservability(configs);

        // Assert
        services.Should().BeEmpty();
    }

    [Fact]
    [Trait("Category", "Observability")]
    public void AddObservability_Should_Register_Metrics_And_Traces_With_A_Connection_String()
    {
        // Arrange
        ServiceCollection services = new();
        IConfiguration configs = BuildConfiguration(FakeConnectionString);

        // Act
        services.AddObservability(configs);

        // Assert
        List<Type> serviceTypes = [.. services.Select(d => d.ServiceType)];
        serviceTypes.Should().Contain(typeof(MeterProvider));
        serviceTypes.Should().Contain(typeof(TracerProvider));
    }

    private static IConfiguration BuildConfiguration(string? connectionString)
    {
        Dictionary<string, string?> values = new()
        {
            ["APPLICATIONINSIGHTS_CONNECTION_STRING"] = connectionString
        };

        ConfigurationBuilder builder = new();
        builder.AddInMemoryCollection(values);
        IConfiguration configs = builder.Build();

        return configs;
    }
}
