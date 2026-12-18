using CqrsApiExample.Application.Common.Authentication;
using CqrsApiExample.Domain.Common.DomainErrors;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;
using FluentValidation;

namespace CqrsApiExample.Application.Auth.Commands.Login;

/// <summary>
///     Checa que o email e a senha estão presentes e não são absurdamente longos. Não
///     checa o formato do email nem as regras de senha: um login só precisa bater com o que foi
///     cadastrado, e dizer mais ajudaria quem tenta adivinhar contas.
/// </summary>
/// <remarks>
///     Os tamanhos máximos são os limites do cadastro. O da senha também mantém
///     strings de megabytes longe do hasher de senhas (lento de propósito).
/// </remarks>
public sealed class LoginCommandValidator : AbstractValidator<LoginCommand>
{
    public LoginCommandValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.Email)
            .NotEmpty().WithErrorCode(Errors.Auth.InvalidEmail.Code)
            .WithMessage(Errors.Auth.InvalidEmail.Description)
            .MaximumLength(Email.MaxLength).WithErrorCode(Errors.Auth.InvalidEmail.Code)
            .WithMessage(Errors.Auth.InvalidEmail.Description);

        RuleFor(x => x.Password)
            .NotEmpty()
            .WithErrorCode(PasswordErrors.InvalidLoginPassword.Code)
            .WithMessage(PasswordErrors.InvalidLoginPassword.Description)
            .MaximumLength(PasswordRules.MaxLength)
            .WithErrorCode(PasswordErrors.InvalidLoginPassword.Code)
            .WithMessage(PasswordErrors.InvalidLoginPassword.Description);
    }
}
