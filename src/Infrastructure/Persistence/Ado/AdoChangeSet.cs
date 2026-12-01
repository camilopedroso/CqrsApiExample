using CqrsApiExample.Domain.Common.Models;

namespace CqrsApiExample.Infrastructure.Persistence.Ado;

/// <summary>
///     O change tracker mínimo do provider ADO.NET: agregados adicionados pelos
///     repositórios no escopo atual (requisição), esperando o
///     <see cref="AdoUnitOfWork.SaveChangesAsync"/>. Hoje só existem inserts,
///     porque os repositórios só expõem <c>Add</c>.
/// </summary>
/// <remarks>
///     Faz o papel do <c>ChangeTracker</c> do EF Core, para os dois providers seguirem o mesmo
///     fluxo: o repositório guarda, a unit of work confirma. Registrado como scoped, então o
///     <see cref="AdoUserRepository"/> e a <see cref="AdoUnitOfWork"/> dividem a mesma instância
///     durante uma requisição, e nada vaza para a próxima. Um escopo é usado por uma requisição
///     de cada vez, então não precisa ser thread-safe.
///     Para suportar updates ou deletes, adicione aqui uma lista por tipo de alteração e os
///     comandos UPDATE/DELETE correspondentes na <see cref="AdoUnitOfWork"/>.
/// </remarks>
internal sealed class AdoChangeSet
{
    // Agregados novos, na ordem em que foram adicionados; a AdoUnitOfWork os insere nessa ordem.
    private readonly List<AggregateRoot> _added = [];

    /// <summary>Visão somente leitura para a unit of work, que a copia antes de gravar.</summary>
    public IReadOnlyList<AggregateRoot> Added => _added;

    /// <summary>Chamado pelo <c>Add</c> dos repositórios. Nada é enviado ao banco aqui.</summary>
    public void Add(AggregateRoot aggregate) => _added.Add(aggregate);

    /// <summary>
    ///     Chamado pela unit of work depois de um commit bem-sucedido, para um segundo
    ///     <c>SaveChangesAsync</c> na mesma requisição não inserir os mesmos agregados de novo.
    ///     Depois de um commit que falhou, os agregados continuam aqui.
    /// </summary>
    public void Clear() => _added.Clear();
}
