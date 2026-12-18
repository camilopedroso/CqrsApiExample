using CqrsApiExample.Domain.Common.DomainErrors;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;
using FluentValidation;

namespace CqrsApiExample.Application.Users.Commands.ChangeUserName;

/// <summary>
///     Checa a entrada antes que ela chegue ao domínio, com os mesmos códigos
///     e mensagens que <c>User.ChangeName</c> devolveria.
/// </summary>
/// <remarks>
///     As regras do nome e do sobrenome são as do
///     <c>CreateUserCommandValidator</c>: os limites vêm dos value objects
///     (<see cref="Name.MaxLength"/>, <see cref="Surname.MaxLength"/>).
/// </remarks>
public sealed class ChangeUserNameCommandValidator : AbstractValidator<ChangeUserNameCommand>
{
    public ChangeUserNameCommandValidator()
    {
        // Um erro por campo: para na primeira regra que falhar.
        RuleLevelCascadeMode = CascadeMode.Stop;

        // A rota já recusa o que não é GUID; sobra o Guid.Empty.
        RuleFor(x => x.Id)
            .NotEmpty().WithErrorCode(Errors.Users.InvalidId.Code)
            .WithMessage(Errors.Users.InvalidId.Description);

        // NotEmpty também recusa strings só com espaços, como Name.Create faz.
        RuleFor(x => x.Name)
            .NotEmpty().WithErrorCode(Errors.Users.InvalidName.Code)
            .WithMessage(Errors.Users.InvalidName.Description)
            .MaximumLength(Name.MaxLength).WithErrorCode(Errors.Users.InvalidName.Code)
            .WithMessage(Errors.Users.InvalidName.Description);

        RuleFor(x => x.Surname)
            .NotEmpty().WithErrorCode(Errors.Users.InvalidSurname.Code)
            .WithMessage(Errors.Users.InvalidSurname.Description)
            .MaximumLength(Surname.MaxLength).WithErrorCode(Errors.Users.InvalidSurname.Code)
            .WithMessage(Errors.Users.InvalidSurname.Description);
    }
}
