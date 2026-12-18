using CqrsApiExample.Domain.UserAggregate;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;

namespace CqrsApiExample.Application.Common.Interfaces.Persistence;

/// <summary>
///     Lado de escrita da funcionalidade de usuários: carrega e rastreia agregados
///     <see cref="User"/>. As mudanças só são persistidas quando
///     <see cref="IUnitOfWork.SaveChangesAsync"/> é chamado. Leituras que só
///     exibem dados passam por <see cref="IUserQueries"/>.
/// </summary>
/// <remarks>
///     <para>
///         Usado só pelos command handlers (um teste de arquitetura proíbe as queries de usá-lo).
///         Expõe só o que os commands precisam, não uma superfície CRUD genérica: um novo command que
///         precise de outra operação a acrescenta aqui.
///     </para>
///     <para>
///         Trabalha com entidades de domínio, nunca com read models, e nunca salva: só rastreia, para
///         que um handler possa fazer várias mudanças e fazer o commit de todas juntas, com os seus
///         eventos de domínio, num único <see cref="IUnitOfWork.SaveChangesAsync"/>.
///     </para>
///     <para>
///         Há duas implementações na Infrastructure, escolhidas por <c>Persistence:Provider</c>:
///         <c>UserRepository</c> (EF Core) e <c>AdoUserRepository</c> (ADO.NET). As duas guardam
///         o agregado no <c>AggregateChangeSet</c> scoped, e a unit of work o grava. As duas são
///         envolvidas pelo <c>UserRepositoryInstrumentationDecorator</c>, então um método novo precisa
///         das duas implementações e do decorator.
///     </para>
/// </remarks>
public interface IUserRepository
{
    /// <summary>
    ///     Carrega o agregado de um usuário gravado, para um command que vai
    ///     agir sobre ele.
    /// </summary>
    /// <remarks>
    ///     Por quê existe, se as telas usam <c>IUserQueries.GetByIdAsync</c>:
    ///     aquele devolve um read model (<c>UserDto</c>) para leitura; este
    ///     devolve o <see cref="User"/>, com as suas regras, para escrita.
    ///     O que vem: o agregado remontado (<c>User.Restore</c>), sem eventos.
    ///     O que acontece depois: o usuário carregado fica registrado, e o
    ///     que mudar nele é gravado no próximo
    ///     <see cref="IUnitOfWork.SaveChangesAsync"/>, com os eventos que ele
    ///     levantar. Não existe um método Update: o handler só muda o
    ///     agregado e confirma.
    ///     Carregar o mesmo id duas vezes na mesma requisição devolve o mesmo
    ///     objeto.
    /// </remarks>
    /// <param name="id">O id do usuário.</param>
    /// <param name="cancellationToken">O token do request.</param>
    /// <returns><see langword="null" /> quando nenhum usuário tem este id.</returns>
    Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Se já existe um usuário gravado com este email.</summary>
    /// <remarks>
    ///     O caminho rápido para emails duplicados, checado antes de <see cref="Add" />. Ele não consegue
    ///     barrar dois requests concorrentes com o mesmo email; o índice único consegue, e então o commit
    ///     lança <c>UniqueConstraintViolationException</c>.
    /// </remarks>
    /// <param name="email">
    ///     O email já normalizado: um <see cref="Email"/> só existe assim.
    /// </param>
    /// <param name="cancellationToken">O token do request.</param>
    Task<bool> ExistsByEmailAsync(
        Email email, CancellationToken cancellationToken);

    /// <summary>
    ///     Rastreia um usuário novo, para ser inserido no próximo <see cref="IUnitOfWork.SaveChangesAsync"/>.
    ///     Nada chega ao banco aqui, por isso o método é síncrono.
    /// </summary>
    /// <param name="user">Um usuário criado por <c>User.Create</c>, então as suas invariantes já valem.</param>
    void Add(User user);
}
