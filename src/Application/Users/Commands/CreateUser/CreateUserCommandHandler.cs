using CqrsApiExample.Application.Common.Exceptions;
using CqrsApiExample.Application.Common.Interfaces.Authentication;
using CqrsApiExample.Application.Common.Interfaces.Persistence;
using CqrsApiExample.Application.Common.Messaging;
using CqrsApiExample.Domain.Common.DomainErrors;
using CqrsApiExample.Domain.Common.Results;
using CqrsApiExample.Domain.UserAggregate;

namespace CqrsApiExample.Application.Users.Commands.CreateUser;

/// <summary>
///     Cria um usuário e o grava, junto com o seu <c>UserCreatedDomainEvent</c>,
///     numa única transação.
/// </summary>
/// <remarks>
///     <para>
///         Quem chama nunca recebe esta classe diretamente: ela vem envolvida em
///         <c>LoggingDecorator</c> → <c>AuthorizationDecorator</c> → <c>ValidationDecorator</c>, então quando
///         <see cref="Handle"/> roda, o <c>CreateUserCommandValidator</c> já checou o formato da
///         entrada. Falhas esperadas (dados inválidos, email duplicado) são devolvidas como
///         erros; qualquer outra exceção sobe até o handler global de exceções da API.
///     </para>
///     <para>
///         Um command handler: grava pelo <see cref="IUserRepository" /> e faz o commit com a
///         <see cref="IUnitOfWork" />, ambos com escopo do request. Nenhum dos dois sabe se há EF Core
///         ou ADO.NET por trás (<c>Persistence:Provider</c>).
///     </para>
///     <para>
///         O controller converte o resultado em HTTP: um <see cref="UserDto" /> vira 201 Created,
///         os erros <c>User.Invalid*</c> viram 400 e <c>User.DuplicateEmail</c> vira 409.
///     </para>
/// </remarks>
public sealed class CreateUserCommandHandler(
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher) : IRequestHandler<CreateUserCommand, Result<UserDto>>
{
    public async Task<Result<UserDto>> Handle(
        CreateUserCommand request,
        CancellationToken cancellationToken)
    {
        // O validator já checou as regras de senha. Daqui em diante só segue o hash:
        // o domínio, o banco e os logs nunca veem a senha em si.
        string passwordHash = passwordHasher.Hash(request.Password);

        // A factory garante as invariantes do domínio (elas repetem as checagens do validator,
        // com os mesmos códigos de erro) e levanta UserCreatedDomainEvent dentro do agregado.
        Result<User> userResult = User.Create(request.Name, request.Surname, request.Email, passwordHash);

        if (userResult.IsError)
        {
            // Repassa os erros do domínio sem mudança. Explícito porque Errors é um
            // IReadOnlyList<Error>, e Result<T> só converte implicitamente de Error,
            // de List<Error> e do valor.
            return Result<UserDto>.Failure(userResult.Errors);
        }

        // Seguro: o resultado foi checado acima (Value lança exceção num resultado de falha).
        User user = userResult.Value;

        // Caminho rápido para o caso comum; o índice único cobre requests concorrentes.
        bool emailAlreadyUsed = await userRepository.ExistsByEmailAsync(user.Email, cancellationToken);

        if (emailAlreadyUsed)
        {
            // Um Error converte implicitamente num Result<UserDto> de falha.
            return Errors.Users.DuplicateEmail;
        }

        // Só rastreia o usuário: repositórios nunca salvam. O commit abaixo é explícito.
        userRepository.Add(user);

        try
        {
            // Também grava o UserCreatedDomainEvent (levantado por User.Create) no outbox, na mesma
            // transação do usuário. Nada é publicado aqui: o background service do outbox entrega
            // o evento aos seus handlers depois, então a resposta não espera por eles.
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            // Outro request gravou o mesmo email entre a checagem acima e este commit.
            // A transação sofreu rollback, então a mensagem do outbox também não foi gravada.
            // O índice do email é o único índice único de Users; uma nova coluna única precisaria
            // distinguir as violações aqui.
            return Errors.Users.DuplicateEmail;
        }

        // Commands devolvem read models, nunca a entidade de domínio. Montado depois do commit, para
        // levar o que foi de fato gravado (o nome sem espaços nas pontas, o email em minúsculas).
        UserDto userDto = UserDto.From(user);

        return userDto;
    }
}
