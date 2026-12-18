namespace CqrsApiExample.Domain.Common.Models;

/// <summary>
///     Ponto de entrada de uma fronteira de consistência. Só as raízes de agregado são
///     carregadas e salvas pelos repositórios, e só elas levantam eventos de domínio.
/// </summary>
/// <remarks>
///     Levantar um evento só o registra em memória, no agregado. O domínio nunca publica
///     nada: quando o command handler faz o commit, a unit of work (EF Core ou ADO.NET) lê
///     os eventos pendentes, grava-os no outbox na mesma transação das mudanças do agregado
///     e os limpa. Depois, o background service do outbox os entrega aos seus handlers.
/// </remarks>
public abstract class AggregateRoot : Entity
{
    // Eventos levantados desde que o agregado foi criado ou carregado, na ordem em que aconteceram.
    // Não são persistidos como parte do agregado: só viajam até o outbox.
    private readonly List<IDomainEvent> _domainEvents = [];

    // Os mesmos dois caminhos da Entity: um agregado novo (Id gerado) ou um
    // que já existe (Id gravado).
    protected AggregateRoot()
    {
    }

    protected AggregateRoot(Guid id) : base(id)
    {
    }

    // Métodos em vez de uma propriedade: GetDomainEvents devolve uma cópia
    // nova a cada chamada, e um método deixa isso claro (de uma propriedade,
    // espera-se sempre o mesmo objeto).

    /// <summary>
    ///     Os eventos levantados e ainda não gravados no outbox. Devolve uma cópia, para que
    ///     quem chama não possa alterar a lista do agregado.
    /// </summary>
    public IReadOnlyList<IDomainEvent> GetDomainEvents() => [.. _domainEvents];

    /// <summary>
    ///     Chamado pela unit of work quando os eventos já estão no outbox, para que um
    ///     save posterior do mesmo agregado não os grave de novo.
    /// </summary>
    public void ClearDomainEvents() => _domainEvents.Clear();

    /// <summary>
    ///     Registra que algo aconteceu com este agregado. Protegido: só o próprio agregado
    ///     decide quais eventos levanta (veja <c>User.Create</c>).
    /// </summary>
    protected void RaiseDomainEvent(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);
}
