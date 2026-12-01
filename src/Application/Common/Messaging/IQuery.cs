namespace CqrsApiExample.Application.Common.Messaging;

/// <summary>Só lê estado (lado de leitura).</summary>
/// <remarks>
///     O seu handler usa só as interfaces de leitura <c>I*Queries</c>, nunca um repositório (um
///     teste de arquitetura garante isso). As queries ficam num namespace <c>.Queries.</c> e têm o nome
///     <c>*Query</c>, por exemplo <c>GetUserByIdQuery : IQuery&lt;Result&lt;UserDto&gt;&gt;</c>.
/// </remarks>
/// <typeparam name="TResult">O que o handler devolve.</typeparam>
public interface IQuery<TResult> : IRequest<TResult>;
