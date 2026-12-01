using CqrsApiExample.Domain.Common.Results;
using CqrsApiExample.Domain.UserAggregate;

namespace CqrsApiExample.Domain.Common.DomainErrors;

public static partial class Errors
{
    public static class Auth
    {
        // Um único erro para "email inexistente" e "senha errada": diferenciá-los deixaria
        // qualquer pessoa descobrir quais emails têm conta.
        public static Error InvalidCredentials => Error.Unauthorized(code: "Auth.InvalidCredentials",
                                                                     description: "Email ou senha incorretos.");

        // Devolvido pelo decorator de autorização. O pipeline HTTP já recusa chamadas anônimas
        // (Request.Unauthorized), então este só aparece para quem chama sem passar por ele.
        public static Error NotAuthenticated => Error.Unauthorized(code: "Auth.NotAuthenticated",
                                                                   description: "Esta requisição exige um usuário autenticado.");

        // Quem chama é conhecido, mas o pedido é sobre dados que ele não pode ver. É de propósito
        // o mesmo erro exista o dado ou não, para que um 403 nunca confirme que um id existe.
        public static Error Forbidden => Error.Forbidden(code: "Auth.Forbidden",
                                                         description: "Você não tem permissão para fazer isto.");

        // Checagens da entrada do login. Só dizem que um campo falta ou é longo demais, nunca
        // se a conta existe.
        public static Error InvalidEmail => Error.Validation(code: "Auth.InvalidEmail",
                                                             description: $"O email é obrigatório e deve ter no máximo {User.EmailMaxLength} caracteres.",
                                                             field: "Email");
        public static Error InvalidPassword => Error.Validation(code: "Auth.InvalidPassword",
                                                                description: $"A senha é obrigatória e deve ter no máximo {User.PasswordMaxLength} caracteres.",
                                                                field: "Password");
    }
}
