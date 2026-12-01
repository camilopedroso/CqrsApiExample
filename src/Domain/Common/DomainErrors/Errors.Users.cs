using CqrsApiExample.Domain.Common.Results;
using CqrsApiExample.Domain.UserAggregate;

namespace CqrsApiExample.Domain.Common.DomainErrors;

public static partial class Errors
{
    public static class Users
    {
        public static Error UserNotFound => Error.NotFound(code: "User.NotFound",
                                                           description: "Usuário não encontrado.");
        public static Error DuplicateEmail => Error.Conflict(code: "User.DuplicateEmail",
                                                             description: "O email já está em uso.");
        public static Error InvalidId => Error.Validation(code: "User.InvalidId",
                                                          description: "O id é obrigatório.",
                                                          field: nameof(User.Id));
        public static Error InvalidName => Error.Validation(code: "User.InvalidName",
                                                            description: $"O nome é obrigatório e deve ter no máximo {User.NameMaxLength} caracteres.",
                                                            field: nameof(User.Name));
        public static Error InvalidSurname => Error.Validation(code: "User.InvalidSurname",
                                                               description: $"O sobrenome é obrigatório e deve ter no máximo {User.SurnameMaxLength} caracteres.",
                                                               field: nameof(User.Surname));
        public static Error InvalidEmail => Error.Validation(code: "User.InvalidEmail",
                                                             description: $"O email é obrigatório, deve ser um endereço válido e ter no máximo {User.EmailMaxLength} caracteres.",
                                                             field: nameof(User.Email));
        // Só o validator devolve este erro: o domínio recebe a senha já com hash.
        public static Error InvalidPassword => Error.Validation(code: "User.InvalidPassword",
                                                                description: $"A senha deve ter entre {User.PasswordMinLength} e {User.PasswordMaxLength} caracteres.",
                                                                field: "Password");
    }
}
