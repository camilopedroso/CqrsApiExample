using CqrsApiExample.Application.Common.Interfaces.Persistence;
using CqrsApiExample.Application.Common.Paging;
using CqrsApiExample.Application.Users;
using CqrsApiExample.Infrastructure.Persistence;
using CqrsApiExample.Infrastructure.Persistence.Decorators;
using CqrsApiExample.Infrastructure.Persistence.Instrumentation;
using FluentAssertions;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Moq;

namespace CqrsApiExample.Infrastructure.IntegrationTests.Persistence;

/// <summary>Sem banco: os decorators medem um provider simulado.</summary>
public sealed class PersistenceInstrumentationTests : IDisposable
{
    private readonly FakeLogger<PersistenceInstrumentation> _logger = new();
    private readonly MetricCollector<double> _metrics = new(meterScope: null,
                                                            PersistenceInstrumentation.MeterName,
                                                            PersistenceInstrumentation.DurationInstrumentName);
    private readonly Mock<IUserQueries> _inner = new();

    public void Dispose() => _metrics.Dispose();

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task Successful_Call_Should_Be_Logged_And_Recorded_With_Provider_And_Operation()
    {
        // Arrange
        var users = new PagedResult<UserDto>([new(Guid.NewGuid(), "John", "Doe", "john@doe.com")], 1, 20, 1);
        _inner.Setup(queries => queries.GetPageAsync(1, 20, It.IsAny<CancellationToken>())).ReturnsAsync(users);
        var queries = CreateQueries(PersistenceProvider.Ado);

        // Act
        var result = await queries.GetPageAsync(1, 20, default);

        // Assert
        result.Should().BeSameAs(users);

        var log = _logger.Collector.GetSnapshot().Should().ContainSingle().Subject;
        log.Level.Should().Be(LogLevel.Information);
        log.Message.Should().StartWith("Persistência Ado UserQueries.GetPage succeeded em ").And.EndWith(" ms");

        var measurement = OwnMeasurements().Should().ContainSingle().Subject;
        measurement.Value.Should().BeGreaterThanOrEqualTo(0);
        measurement.Tags["provider"].Should().Be("Ado");
        measurement.Tags["outcome"].Should().Be("succeeded");
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task Failed_Call_Should_Be_Recorded_As_Failed_And_Rethrown_Without_Logging_The_Exception()
    {
        // Arrange
        _inner.Setup(queries => queries.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
              .ThrowsAsync(new InvalidOperationException("The database is down."));
        var queries = CreateQueries(PersistenceProvider.EfCore);

        // Act
        var act = () => queries.GetByIdAsync(Guid.NewGuid(), default);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("The database is down.");

        var log = _logger.Collector.GetSnapshot().Should().ContainSingle().Subject;
        log.Message.Should().StartWith("Persistência EfCore UserQueries.GetById failed em ");
        log.Exception.Should().BeNull("the global exception handler logs the exception once");

        OwnMeasurements().Should().ContainSingle().Which.Tags["outcome"].Should().Be("failed");
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task Cancelled_Call_Should_Be_Recorded_As_Cancelled()
    {
        // Arrange
        _inner.Setup(queries => queries.GetPageAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
              .ThrowsAsync(new OperationCanceledException());
        var queries = CreateQueries(PersistenceProvider.Ado);

        // Act
        var act = () => queries.GetPageAsync(1, 20, default);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        OwnMeasurements().Should().ContainSingle().Which.Tags["outcome"].Should().Be("cancelled");
    }

    private UserQueriesInstrumentationDecorator CreateQueries(PersistenceProvider provider)
    {
        var instrumentation = new PersistenceInstrumentation(
            Options.Create(new PersistenceOptions { Provider = provider }), _logger);
        return new UserQueriesInstrumentationDecorator(_inner.Object, instrumentation);
    }

    // O meter é estático, então testes rodando em paralelo registram no mesmo instrumento:
    // fica só com as medições das operações que esta classe chama no próprio stub.
    private IEnumerable<CollectedMeasurement<double>> OwnMeasurements() =>
        _metrics.GetMeasurementSnapshot()
                .Where(measurement => measurement.Tags.TryGetValue("operation", out var operation)
                                      && operation is "UserQueries.GetPage" or "UserQueries.GetById");
}
