namespace CqrsApiExample.Domain.Common.Models;

/// <summary>
///     Classe base das entidades: duas entidades são iguais quando têm o mesmo tipo e
///     a mesma identidade, qualquer que seja o estado das suas propriedades.
/// </summary>
public abstract class Entity : IEquatable<Entity>
{
    // Uma entidade nova: gera o próprio Id (Guid v7, ordenado pelo tempo).
    protected Entity()
    {
        Id = Guid.CreateVersion7();
    }

    // Uma entidade que já existe, remontada com o Id que foi gravado (veja
    // User.Restore). Guid.Empty é um bug de quem chama, não uma entrada.
    protected Entity(Guid id)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException(
                "Uma entidade que já existe precisa do seu Id.", nameof(id));
        }

        Id = id;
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
