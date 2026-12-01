using CqrsApiExample.Domain.UserAggregate;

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
///         <c>UserRepository</c> (EF Core, rastreia no <c>DbContext</c>) e
///         <c>AdoUserRepository</c> (ADO.NET, rastreia no <c>AdoChangeSet</c> scoped). As duas são
///         envolvidas pelo <c>UserRepositoryInstrumentationDecorator</c>, então um método novo precisa
///         das duas implementações e do decorator.
///     </para>
/// </remarks>
public interface IUserRepository
{
    /// <summary>Se já existe um usuário gravado com este email.</summary>
    /// <remarks>
    ///     O caminho rápido para emails duplicados, checado antes de <see cref="Add" />. Ele não consegue
    ///     barrar dois requests concorrentes com o mesmo email; o índice único consegue, e então o commit
    ///     lança <c>UniqueConstraintViolationException</c>.
    /// </remarks>
    /// <param name="email">
    ///     O email normalizado (sem espaços nas pontas e em minúsculas, como <c>User.Create</c> o grava),
    ///     então passe <c>user.Email</c>, não a entrada crua.
    /// </param>
    /// <param name="cancellationToken">O token do request.</param>
    Task<bool> ExistsByEmailAsync(string email, CancellationToken cancellationToken);

    /// <summary>
    ///     Rastreia um usuário novo, para ser inserido no próximo <see cref="IUnitOfWork.SaveChangesAsync"/>.
    ///     Nada chega ao banco aqui, por isso o método é síncrono.
    /// </summary>
    /// <param name="user">Um usuário criado por <c>User.Create</c>, então as suas invariantes já valem.</param>
    void Add(User user);
}
