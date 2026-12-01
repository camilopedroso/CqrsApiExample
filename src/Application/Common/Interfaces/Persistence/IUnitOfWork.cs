using CqrsApiExample.Application.Common.Exceptions;

namespace CqrsApiExample.Application.Common.Interfaces.Persistence;

/// <summary>
///     Faz o commit, numa única transação, de todas as mudanças rastreadas pelos
///     repositórios do escopo atual.
/// </summary>
/// <remarks>
///     <para>
///         Só do lado de escrita. Os repositórios (<see cref="IUserRepository" />) adicionam e rastreiam
///         agregados, mas nunca salvam; um command handler decide quando o trabalho acabou e chama
///         <see cref="SaveChangesAsync" /> uma vez. Os query handlers nunca a usam.
///     </para>
///     <para>
///         O mesmo commit grava os eventos de domínio levantados pelos agregados salvos como linhas do
///         outbox, então as mudanças e os seus eventos existem juntos ou não existem. Os handlers nunca
///         publicam eventos eles mesmos; o outbox os entrega depois do commit.
///     </para>
///     <para>
///         Scoped (uma por request), como os repositórios cujas mudanças ela grava. Há duas
///         implementações na Infrastructure, escolhidas por <c>Persistence:Provider</c>:
///         <c>UnitOfWork</c> (EF Core) e <c>AdoUnitOfWork</c> (ADO.NET), as duas envolvidas pelo
///         <c>UnitOfWorkInstrumentationDecorator</c>, para logs e métricas.
///     </para>
/// </remarks>
public interface IUnitOfWork
{
    /// <summary>
    ///     Grava as mudanças rastreadas e os seus eventos de domínio numa única transação.
    ///     Falhas transitórias do banco são repetidas dentro da chamada.
    /// </summary>
    /// <param name="cancellationToken">O token do request; cancelar aborta o commit.</param>
    /// <exception cref="UniqueConstraintViolationException">
    ///     Uma restrição de unicidade (por exemplo, um índice único) foi violada. É a única falha de banco
    ///     traduzida para a Application: a transação sofreu rollback, e um handler pode capturá-la e
    ///     devolver um erro esperado (por exemplo <c>User.DuplicateEmail</c>, 409).
    ///     Qualquer outra falha sobe até o handler global de exceções.
    /// </exception>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
