using CqrsApiExample.Domain.Common.Models;

namespace CqrsApiExample.Infrastructure.Persistence;

/// <summary>
///     Os agregados adicionados pelos repositórios no escopo atual
///     (requisição), esperando o <c>SaveChangesAsync</c> da unit of work.
///     Hoje só existem inserts, porque os repositórios só expõem <c>Add</c>.
/// </summary>
/// <remarks>
///     Por quê: o EF Core rastreia data models, não agregados, então o
///     change tracker dele não vê os eventos de domínio. Este conjunto
///     guarda os agregados para os dois providers seguirem o mesmo fluxo: o
///     repositório guarda, a unit of work converte em data models, grava e
///     leva os eventos ao outbox.
///     Registrado como scoped, então o repositório e a unit of work dividem
///     a mesma instância durante uma requisição, e nada vaza para a
///     próxima. Um escopo é usado por uma requisição de cada vez, então não
///     precisa ser thread-safe.
///     Para suportar updates ou deletes, adicione aqui uma lista por tipo de
///     alteração, e o tratamento correspondente nas duas unit of work.
/// </remarks>
internal sealed class AggregateChangeSet
{
    // Agregados novos, na ordem em que foram adicionados; as unit of work os
    // gravam nessa ordem.
    private readonly List<AggregateRoot> _added = [];

    /// <summary>
    ///     Visão somente leitura para a unit of work, que a copia antes de
    ///     gravar.
    /// </summary>
    public IReadOnlyList<AggregateRoot> Added => _added;

    /// <summary>
    ///     Chamado pelo <c>Add</c> dos repositórios. Nada é enviado ao banco
    ///     aqui.
    /// </summary>
    public void Add(AggregateRoot aggregate) => _added.Add(aggregate);

    /// <summary>
    ///     Chamado pela unit of work quando os agregados já foram entregues à
    ///     gravação, para um segundo <c>SaveChangesAsync</c> na mesma
    ///     requisição não os gravar de novo.
    /// </summary>
    public void Clear() => _added.Clear();
}
