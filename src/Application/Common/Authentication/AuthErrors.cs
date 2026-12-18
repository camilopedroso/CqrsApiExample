using CqrsApiExample.Domain.Common.Results;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;

namespace CqrsApiExample.Application.Common.Authentication;

/// <summary>
///     Os erros de autenticação e autorização: login, usuário anônimo e
///     acesso negado.
/// </summary>
/// <remarks>
///     Por quê aqui e não no domínio: quem pode chamar o quê é uma regra da
///     aplicação, não uma invariante de algum agregado.
///     Os códigos continuam na área <c>Auth</c>, como antes de saírem do
///     domínio: eles fazem parte do contrato da API.
///     Onde é usado: no login (<c>LoginCommandHandler</c>,
///     <c>LoginCommandValidator</c>) e no <c>AuthorizationDecorator</c>.
/// </remarks>
public static class AuthErrors
{
    // Um único erro para "email inexistente" e "senha errada":
    // diferenciá-los deixaria qualquer pessoa descobrir quais emails têm
    // conta.
    public static Error InvalidCredentials => Error.Unauthorized(
        code: "Auth.InvalidCredentials",
        description: "Email ou senha incorretos.");

    // Devolvido pelo decorator de autorização. O pipeline HTTP já recusa
    // chamadas anônimas (Request.Unauthorized), então este só aparece para
    // quem chama sem passar por ele.
    public static Error NotAuthenticated => Error.Unauthorized(
        code: "Auth.NotAuthenticated",
        description: "Esta requisição exige um usuário autenticado.");

    // Quem chama é conhecido, mas o pedido é sobre dados que ele não pode
    // ver. É sempre o mesmo erro, exista o dado ou não, para que um 403
    // nunca confirme que um id existe.
    public static Error Forbidden => Error.Forbidden(
        code: "Auth.Forbidden",
        description: "Você não tem permissão para fazer isto.");

    // Checagem do email no login. Só diz que o campo falta ou é longo
    // demais, nunca se a conta existe. O erro da senha do login fica em
    // PasswordErrors.
    public static Error InvalidEmail => Error.Validation(
        code: "Auth.InvalidEmail",
        description: "O email é obrigatório e deve ter no máximo "
                     + $"{Email.MaxLength} caracteres.",
        field: "Email");
}
