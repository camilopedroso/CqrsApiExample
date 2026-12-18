namespace CqrsApiExample.Domain.Common.Models;

/// <summary>
///     Classe base das entidades: duas entidades são iguais quando têm o mesmo tipo e
///     a mesma identidade, qualquer que seja o estado das suas propriedades.
/// </summary>
public abstract class Entity : IEquatable<Entity>
{
    protected Entity()
    {
        Id = Guid.CreateVersion7();
    }

    public Guid Id { get; private init; }

    // A auditoria (quando e por quem cada linha foi criada e alterada) não
    // é do domínio: ela mora nos data models da Infrastructure
    // (AuditableDataModel).

    public bool Equals(Entity? other)
    {
        return other is not null
            && other.GetType() == GetType()
            && Id == other.Id;
    }

    public override bool Equals(object? obj)
    {
        return Equals(obj as Entity);
    }

    public override int GetHashCode()
    {
        return Id.GetHashCode();
    }

    public static bool operator ==(Entity? left, Entity? right)
    {
        return Equals(left, right);
    }

    public static bool operator !=(Entity? left, Entity? right)
    {
        return !Equals(left, right);
    }
}
