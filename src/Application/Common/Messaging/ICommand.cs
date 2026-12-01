namespace CqrsApiExample.Application.Common.Messaging;

/// <summary>Altera estado (lado de escrita).</summary>
/// <remarks>
///     O seu handler usa repositórios e faz o commit com <c>IUnitOfWork</c>. Mesmo assim devolve um read
///     model (por exemplo <c>UserDto</c>), nunca uma entidade de domínio. Um teste de arquitetura exige que
///     os commands fiquem num namespace <c>.Commands.</c> e tenham o nome <c>*Command</c>, por exemplo
///     <c>CreateUserCommand : ICommand&lt;Result&lt;UserDto&gt;&gt;</c>.
/// </remarks>
/// <typeparam name="TResult">O que o handler devolve.</typeparam>
public interface ICommand<TResult> : IRequest<TResult>;
