using CqrsApiExample.Application.Auth;
using CqrsApiExample.Application.Common.Paging;
using CqrsApiExample.Application.Users;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;

namespace CqrsApiExample.Application.Common.Interfaces.Persistence;

/// <summary>
///     Lado de leitura da funcionalidade de usuários: devolve read models direto do
///     banco, sem carregar nem rastrear agregados.
/// </summary>
/// <remarks>
///     <para>
///         A divisão do CQRS: os query handlers dependem só desta interface, e os command handlers usam
///         <see cref="IUserRepository" />. Um teste de arquitetura proíbe as queries de usar o
///         repositório. Assim, as leituras pulam o modelo de domínio por inteiro: nenhum agregado é
///         montado, nenhuma invariante roda, e só as colunas de que o <see cref="UserDto" /> precisa são lidas.
///     </para>
///     <para>
///         Há duas implementações na Infrastructure, escolhidas por <c>Persistence:Provider</c>:
///         <c>UserQueries</c> (EF Core, <c>AsNoTracking</c> + <c>Select</c>) e
///         <c>AdoUserQueries</c> (SQL escrito à mão). As duas são envolvidas pelo
///         <c>UserQueriesInstrumentationDecorator</c>, para logs e métricas.
///     </para>
///     <para>
///         Para acrescentar uma leitura, acrescente aqui um método que devolva um read model, implemente-o
///         nos dois providers e acrescente-o ao decorator.
///     </para>
/// </remarks>
public interface IUserQueries
{
    /// <summary>Uma página de usuários, dos mais antigos para os mais novos (ordenados por <c>CreatedAt</c>, depois <c>Id</c>), e o total.</summary>
    /// <param name="page">O número da página, a partir de 1 (já validado).</param>
    /// <param name="pageSize">Usuários por página (já validado contra o máximo).</param>
    /// <param name="cancellationToken">O token do request.</param>
    /// <returns>Uma página vazia quando não há usuários ou a página está depois da última.</returns>
    Task<PagedResult<UserDto>> GetPageAsync(int page, int pageSize, CancellationToken cancellationToken);

    /// <summary>Um usuário pelo id.</summary>
    /// <param name="id">O id do usuário.</param>
    /// <param name="cancellationToken">O token do request.</param>
    /// <returns>
    ///     <see langword="null" /> quando nenhum usuário tem este id. Aqui não é um erro: o query handler
    ///     o transforma em <c>User.NotFound</c> (404).
    /// </returns>
    Task<UserDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>O id, o email e o hash da senha do usuário com este email, para o login.</summary>
    /// <param name="email">
    ///     O email já normalizado, como está gravado: a busca é por igualdade
    ///     exata.
    /// </param>
    /// <param name="cancellationToken">O token do request.</param>
    /// <returns><see langword="null" /> quando nenhum usuário tem este email.</returns>
    Task<UserCredentialsDto?> GetCredentialsByEmailAsync(
        Email email, CancellationToken cancellationToken);
}
