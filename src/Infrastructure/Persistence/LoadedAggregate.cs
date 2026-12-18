using CqrsApiExample.Domain.Common.Models;
using CqrsApiExample.Infrastructure.Persistence.DataModels;

namespace CqrsApiExample.Infrastructure.Persistence;

/// <summary>
///     Um agregado carregado do banco, e o data model que foi lido para
///     montá-lo.
/// </summary>
/// <remarks>
///     Para que serve: na hora de salvar, a unit of work converte o agregado
///     de novo em data model e compara com <see cref="Original"/>. Só o que
///     mudou é gravado, e um agregado que não mudou não gera escrita.
///     No EF Core, <see cref="Original"/> é a instância que o contexto
///     rastreia; no ADO.NET, é a cópia lida pelo repositório.
/// </remarks>
internal sealed record LoadedAggregate(AggregateRoot Aggregate,
                                       AuditableDataModel Original);
