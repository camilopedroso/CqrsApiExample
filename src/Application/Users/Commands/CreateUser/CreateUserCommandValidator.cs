using CqrsApiExample.Application.Common.Authentication;
using CqrsApiExample.Domain.Common.DomainErrors;
using CqrsApiExample.Domain.UserAggregate;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;
using FluentValidation;

namespace CqrsApiExample.Application.Users.Commands.CreateUser;

/// <summary>
///     Checa a entrada antes que ela chegue ao domínio. Toda regra reutiliza o
///     código e a mensagem do erro de domínio correspondente, então uma falha tem a mesma
///     identidade e o mesmo texto seja qual for a camada que a pegou.
/// </summary>
/// <remarks>
///     <para>
///         Encontrado por varredura do assembly (<c>AddValidatorsFromAssembly</c>) e executado pelo
///         <c>ValidationDecorator</c> antes do <see cref="CreateUserCommandHandler" />. Quando uma regra falha,
///         o handler não é chamado, e o cliente recebe um 400 ValidationProblemDetails cujos
///         <c>errors</c> são agrupados por campo (<c>Name</c>, <c>Surname</c>, <c>Email</c>) e cujos
///         <c>errorCodes</c> trazem os códigos definidos abaixo.
///     </para>
///     <para>
///         A validação acontece duas vezes de propósito: esta classe checa o formato da entrada, e
///         <c>User.Create</c> protege as invariantes do domínio. Os limites vêm das constantes da entidade
///         (<c>User.NameMaxLength</c>...), as mesmas que o mapeamento do EF usa para o tamanho das
///         colunas. Duas checagens existem só aqui: o formato do email e o tamanho do valor cru
///         (<c>User.Create</c> mede depois de tirar os espaços das pontas).
///     </para>
///     <para>
///         Toda regra precisa chamar <c>WithErrorCode</c> e <c>WithMessage</c>; senão os códigos padrão
///         do FluentValidation (<c>NotEmptyValidator</c>...) chegariam ao cliente, e a mensagem padrão
///         seria diferente da que o domínio devolve para o mesmo código.
///     </para>
/// </remarks>
public sealed class CreateUserCommandValidator : AbstractValidator<CreateUserCommand>
{
    public CreateUserCommandValidator()
    {
        // Um erro por campo: para na primeira regra que falhar. Sem isso, um email vazio
        // também falharia em EmailAddress, e o campo teria dois erros.
        RuleLevelCascadeMode = CascadeMode.Stop;

        // NotEmpty também recusa strings só com espaços, como User.Create faz.
        RuleFor(x => x.Name)
            .NotEmpty().WithErrorCode(Errors.Users.InvalidName.Code)
            .WithMessage(Errors.Users.InvalidName.Description)
            .MaximumLength(User.NameMaxLength).WithErrorCode(Errors.Users.InvalidName.Code)
            .WithMessage(Errors.Users.InvalidName.Description);

        RuleFor(x => x.Surname)
            .NotEmpty().WithErrorCode(Errors.Users.InvalidSurname.Code)
            .WithMessage(Errors.Users.InvalidSurname.Description)
            .MaximumLength(User.SurnameMaxLength).WithErrorCode(Errors.Users.InvalidSurname.Code)
            .WithMessage(Errors.Users.InvalidSurname.Description);

        // As regras rodam em ordem, então as checagens baratas vêm primeiro. EmailAddress é uma checagem
        // frouxa (um '@' com texto dos dois lados); só enviar um email prova que o endereço existe.
        RuleFor(x => x.Email)
            .NotEmpty().WithErrorCode(Errors.Users.InvalidEmail.Code)
            .WithMessage(Errors.Users.InvalidEmail.Description)
            .MaximumLength(Email.MaxLength).WithErrorCode(Errors.Users.InvalidEmail.Code)
            .WithMessage(Errors.Users.InvalidEmail.Description)
            .EmailAddress().WithErrorCode(Errors.Users.InvalidEmail.Code)
            .WithMessage(Errors.Users.InvalidEmail.Description);

        // Só o tamanho, como a orientação atual (NIST SP 800-63B) recomenda: nenhuma mistura forçada de
        // tipos de caractere. O máximo mantém entradas enormes longe do hasher, que é lento.
        // A mensagem do erro informa os dois limites de uma vez. As regras e
        // o erro ficam na Application (PasswordRules, PasswordErrors): o
        // domínio só recebe o hash.
        RuleFor(x => x.Password)
            .NotEmpty()
            .WithErrorCode(PasswordErrors.InvalidNewPassword.Code)
            .WithMessage(PasswordErrors.InvalidNewPassword.Description)
            .Length(PasswordRules.MinLength, PasswordRules.MaxLength)
            .WithErrorCode(PasswordErrors.InvalidNewPassword.Code)
            .WithMessage(PasswordErrors.InvalidNewPassword.Description);
    }
}
