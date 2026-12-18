using CqrsApiExample.Application.Common.Interfaces.Persistence;
using CqrsApiExample.Application.Common.Messaging;
using CqrsApiExample.Domain.Common.DomainErrors;
using CqrsApiExample.Domain.Common.Results;
using CqrsApiExample.Domain.UserAggregate;

namespace CqrsApiExample.Application.Users.Commands.ChangeUserName;

/// <summary>
///     Carrega o usuário, troca o nome pelo domínio e grava a mudança.
/// </summary>
/// <remarks>
///     <para>
///         Quando <see cref="Handle"/> roda, o <c>AuthorizationDecorator</c>
///         já garantiu que quem chama é o dono ou um administrador, e o
///         <see cref="ChangeUserNameCommandValidator"/> já checou a entrada.
///     </para>
///     <para>
///         Por quê não há um <c>Update</c> no repositório: o usuário
///         carregado fica registrado, e a unit of work grava o que mudou
///         nele. O handler só muda o agregado e confirma.
///     </para>
///     <para>
///         O controller responde 200 com o usuário, 404
///         <c>User.NotFound</c> ou 400 <c>User.Invalid*</c>.
///     </para>
/// </remarks>
public sealed class ChangeUserNameCommandHandler(
    IUserRepository userRepository,
    IUnitOfWork unitOfWork) : IRequestHandler<ChangeUserNameCommand, Result<UserDto>>
{
    public async Task<Result<UserDto>> Handle(
        ChangeUserNameCommand request,
        CancellationToken cancellationToken)
    {
        // O agregado, não um read model: só ele tem as regras para mudar.
        User? user = await userRepository.GetByIdAsync(request.Id, cancellationToken);

        if (user is null)
        {
            return Errors.Users.UserNotFound;
        }

        // O domínio garante as invariantes de novo (os mesmos códigos do
        // validator). Se falhar, nada mudou no usuário.
        Result<User> changeResult = user.ChangeName(request.Name, request.Surname);

        if (changeResult.IsError)
        {
            return Result<UserDto>.Failure(changeResult.Errors);
        }

        // Grava só as colunas que mudaram; se o nome é o mesmo, nada é
        // enviado ao banco.
        await unitOfWork.SaveChangesAsync(cancellationToken);

        // Montado depois do commit, com o que foi gravado (sem os espaços
        // das pontas).
        UserDto userDto = UserDto.From(user);

        return userDto;
    }
}
