using System.Reflection;
using CqrsApiExample.Domain.Common.Models;

namespace CqrsApiExample.Infrastructure.Persistence.Ado;

/// <summary>
///     Preenche <see cref="Entity.CreatedAt"/> e <see cref="Entity.CreatedBy"/>, que têm setters
///     privados, como o <c>AuditableEntityInterceptor</c> do EF Core faz pelo change
///     tracker. A reflection mantém o domínio sem saber da persistência.
/// </summary>
internal static class AuditFields
{
    private static readonly PropertyInfo CreatedAt = FindProperty(nameof(Entity.CreatedAt));
    private static readonly PropertyInfo CreatedBy = FindProperty(nameof(Entity.CreatedBy));

    /// <summary>Marca uma entidade nova com quando e por quem ela foi criada (null quando anônimo).</summary>
    public static void SetCreated(Entity entity, DateTime at, Guid? by)
    {
        CreatedAt.SetValue(entity, at);
        CreatedBy.SetValue(entity, by);
    }

    private static PropertyInfo FindProperty(string name) =>
        typeof(Entity).GetProperty(name)
        ?? throw new InvalidOperationException($"{nameof(Entity)}.{name} não encontrada.");
}
