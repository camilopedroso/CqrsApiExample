using CqrsApiExample.Application.Common.Interfaces.Persistence;
using CqrsApiExample.Domain.UserAggregate;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;
using CqrsApiExample.Infrastructure.Persistence.DataModels;
using Microsoft.EntityFrameworkCore;

namespace CqrsApiExample.Infrastructure.Persistence.Repositories;

/// <summary>
///     Versão EF Core do repositório de usuários. Só lado de escrita: expõe
///     o que os comandos usam e nunca salva.
/// </summary>
/// <remarks>
///     O <see cref="Add"/> só guarda o agregado no
///     <see cref="AggregateChangeSet"/>, e o <see cref="GetByIdAsync"/>
///     registra lá o que carrega. A <see cref="UnitOfWork"/> converte os
///     agregados em <c>UserDataModel</c> e grava o que mudou quando o
///     handler confirma.
/// </remarks>
internal sealed class UserRepository(
    ApplicationDbContext context,
    AggregateChangeSet changes) : IUserRepository
{
    public async Task<User?> GetByIdAsync(
        Guid id, CancellationToken cancellationToken)
    {
        // Já carregado nesta requisição: o mesmo objeto, nunca uma segunda
        // cópia (identity map).
        User? alreadyLoaded = changes.FindLoaded<User>(id);

        if (alreadyLoaded is not null)
        {
            return alreadyLoaded;
        }

        // Com tracking: o contexto passa a rastrear o data model, e a
        // UnitOfWork copia para ele o que mudar no agregado.
        UserDataModel? dataModel = await context.Users
                                                .SingleOrDefaultAsync(u => u.Id == id, cancellationToken);

        if (dataModel is null)
        {
            return null;
        }

        User user = DataModelMapper.ToAggregate(dataModel);
        changes.Track(user, dataModel);

        return user;
    }

    public Task<bool> ExistsByEmailAsync(
        Email email, CancellationToken cancellationToken)
    {
        // A tabela guarda o texto normalizado, o mesmo que Email.Value.
        string emailValue = email.Value;
        return context.Users.AnyAsync(u => u.Email == emailValue, cancellationToken);
    }

    public void Add(User user)
    {
        changes.Add(user);
    }
}
