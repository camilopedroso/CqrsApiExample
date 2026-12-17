namespace CqrsApiExample.Infrastructure.Persistence.Instrumentation;

/// <summary>
///     O nome do meter das métricas de persistência, para quem as exporta.
/// </summary>
/// <remarks>
///     Por quê: o <see cref="PersistenceInstrumentation"/> é <c>internal</c>,
///     e a API precisa do nome para assinar o meter no OpenTelemetry.
///     Onde é usado: no <c>AddObservability</c> da API
///     (<c>Api/DependencyInjection.cs</c>) e no próprio
///     <see cref="PersistenceInstrumentation"/>, que cria o meter com ele.
/// </remarks>
public static class PersistenceMeter
{
    public const string Name = "CqrsApiExample.Persistence";
}
