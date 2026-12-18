using CqrsApiExample.Domain.Common.Results;

namespace CqrsApiExample.Application.Common.Authentication;

/// <summary>
///     Os erros de entrada da senha. Só os validators os devolvem: o domínio
///     recebe a senha já com hash.
/// </summary>
/// <remarks>
///     Os códigos continuam nas áreas <c>User</c> e <c>Auth</c>, como antes de
///     saírem do domínio: eles fazem parte do contrato da API.
/// </remarks>
public static class PasswordErrors
{
    /// <summary>A senha do cadastro está fora dos limites.</summary>
    public static Error InvalidNewPassword => Error.Validation(
        code: "User.InvalidPassword",
        description: $"A senha deve ter entre {PasswordRules.MinLength} e "
                     + $"{PasswordRules.MaxLength} caracteres.",
        field: "Password");

    /// <summary>
    ///     A senha do login está vazia ou é longa demais. Não diz mais que
    ///     isso, para não ajudar quem tenta adivinhar contas.
    /// </summary>
    public static Error InvalidLoginPassword => Error.Validation(
        code: "Auth.InvalidPassword",
        description: "A senha é obrigatória e deve ter no máximo "
                     + $"{PasswordRules.MaxLength} caracteres.",
        field: "Password");
}
