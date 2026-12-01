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

    // Os campos de auditoria são preenchidos pela camada de persistência, nunca pelo domínio.
    public DateTime CreatedAt { get; private set; }
    public DateTime? ModifiedAt { get; private set; }

    // Quem fez a mudança: o id do usuário autenticado, ou null quando ninguém estava logado
    // (um auto-cadastro, o seed de desenvolvimento, um job em background). Só um id, sem
    // foreign key: um registro de auditoria precisa sobreviver ao que acontecer com o usuário que ele cita.
    public Guid? CreatedBy { get; private set; }
    public Guid? ModifiedBy { get; private set; }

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
