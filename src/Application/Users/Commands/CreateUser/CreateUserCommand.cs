using System.Text;
using CqrsApiExample.Application.Common.Messaging;
using CqrsApiExample.Domain.Common.Results;

namespace CqrsApiExample.Application.Users.Commands.CreateUser;

/// <summary>Cadastra um novo usuário.</summary>
/// <remarks>
///     <para>
///         A entrada própria da Application, separada do contrato da API: o <c>UsersController</c> a monta
///         a partir do corpo <c>CreateUserRequest</c>, para que o formato HTTP possa mudar sem mexer
///         no caso de uso.
///     </para>
///     <para>
///         Os valores chegam exatamente como o cliente os enviou. O <see cref="CreateUserCommandValidator" />
///         checa o formato deles primeiro (vazio, longo demais, não é um email); depois o
///         <see cref="CreateUserCommandHandler" /> cria o usuário com <c>User.Create</c>, que
///         tira os espaços das pontas, grava o email em minúsculas e garante as invariantes de novo.
///     </para>
///     <para>
///         Um command, por isso fica em <c>.Commands.</c> e o seu handler grava pelo repositório
///         e pela unit of work. Mesmo assim responde com um read model <see cref="UserDto" />, nunca com a
///         entidade <c>User</c>. Um record porque é um valor imutável, só com dados.
///     </para>
/// </remarks>
/// <param name="Name">O nome do usuário.</param>
/// <param name="Surname">O sobrenome do usuário.</param>
/// <param name="Email">O endereço de email; não pode pertencer a outro usuário (senão, 409).</param>
/// <param name="Password">
///     A senha em texto puro com a qual o usuário vai fazer login. O handler gera o hash dela; ela nunca
///     é gravada nem logada como foi digitada.
/// </param>
public sealed record CreateUserCommand(
    string Name,
    string Surname,
    string Email,
    string Password) : ICommand<Result<UserDto>>
{
    // O ToString de um record imprime todas as propriedades. Isto substitui a lista de membros gerada,
    // para que a senha nunca apareça num log ou numa mensagem de exceção por acidente.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"Name = {Name}, Surname = {Surname}, Email = {Email}, Password = ***");

        return true;
    }
}
