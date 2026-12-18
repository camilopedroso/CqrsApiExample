using CqrsApiExample.Domain.Common.Models;
using CqrsApiExample.Infrastructure.Persistence.DataModels;

namespace CqrsApiExample.Infrastructure.Persistence;

/// <summary>
///     Os agregados do escopo atual (requisição) que a unit of work precisa
///     gravar: os adicionados pelos repositórios e os carregados por eles.
/// </summary>
/// <remarks>
///     Por quê: o EF Core rastreia data models, não agregados, então o
///     change tracker dele não vê os agregados nem os seus eventos de
///     domínio. Este conjunto os guarda para os dois providers seguirem o
///     mesmo fluxo: o repositório registra, a unit of work converte em data
///     models, grava o que mudou e leva os eventos ao outbox.
///     Registrado como scoped, então o repositório e a unit of work dividem
///     a mesma instância durante uma requisição, e nada vaza para a
///     próxima. Um escopo é usado por uma requisição de cada vez, então não
///     precisa ser thread-safe.
///     Ainda não há remoção: para suportar deletes, adicione aqui uma lista
///     para eles, e o tratamento correspondente nas duas unit of work.
/// </remarks>
internal sealed class AggregateChangeSet
{
    // Agregados novos, na ordem em que foram adicionados; as unit of work os
    // gravam nessa ordem.
    private readonly List<AggregateRoot> _added = [];

    // Agregados carregados, com o data model lido para cada um.
    private readonly List<LoadedAggregate> _loaded = [];

    /// <summary>
    ///     Visão somente leitura para a unit of work, que a copia antes de
    ///     gravar.
    /// </summary>
    public IReadOnlyList<AggregateRoot> Added => _added;

    /// <summary>Os agregados carregados neste escopo.</summary>
    public IReadOnlyList<LoadedAggregate> Loaded => _loaded;

    /// <summary>
    ///     Chamado pelo <c>Add</c> dos repositórios. Nada é enviado ao banco
    ///     aqui.
    /// </summary>
    public void Add(AggregateRoot aggregate) => _added.Add(aggregate);

    /// <summary>
    ///     Chamado pelos repositórios ao carregar um agregado: a partir daqui,
    ///     o que mudar nele é gravado no próximo <c>SaveChangesAsync</c>, sem
    ///     o handler precisar chamar nada.
    /// </summary>
    public void Track(AggregateRoot aggregate, AuditableDataModel original)
    {
        LoadedAggregate loaded = new(aggregate, original);
        _loaded.Add(loaded);
    }

    /// <summary>
    ///     O agregado já carregado com este id, se houver (um identity map).
    /// </summary>
    /// <remarks>
    ///     Por quê: carregar o mesmo id duas vezes na mesma requisição
    ///     devolve o mesmo objeto, então duas cópias do mesmo usuário nunca
    ///     disputam qual alteração vale.
    /// </remarks>
    public TAggregate? FindLoaded<TAggregate>(Guid id)
        where TAggregate : AggregateRoot
    {
        foreach (LoadedAggregate loaded in _loaded)
        {
            if (loaded.Aggregate is TAggregate aggregate && aggregate.Id == id)
            {
                return aggregate;
            }
        }

        return null;
    }

    /// <summary>
    ///     Chamado pela unit of work quando os agregados novos já foram
    ///     entregues à gravação, para um segundo <c>SaveChangesAsync</c> na
    ///     mesma requisição não os inserir de novo.
    /// </summary>
    public void ClearAdded() => _added.Clear();

    /// <summary>
    ///     Chamado pela unit of work depois de gravar, com o que agora está no
    ///     banco: um segundo <c>SaveChangesAsync</c> compara com isso, e não
    ///     com o que foi lido no começo.
    /// </summary>
    public void ReplaceLoaded(IEnumerable<LoadedAggregate> saved)
    {
        List<LoadedAggregate> savedList = [.. saved];
        _loaded.Clear();
        _loaded.AddRange(savedList);
    }
}
