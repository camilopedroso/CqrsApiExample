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
///     <see cref="AggregateChangeSet"/>; a <see cref="UnitOfWork"/> o
///     converte em <c>UserDataModel</c> e o grava quando o handler confirma.
/// </remarks>
internal sealed class UserRepository(
    ApplicationDbContext context,
    AggregateChangeSet changes) : IUserRepository
{
    public async Task<User?> GetByIdAsync(
        Guid id, CancellationToken cancellationToken)
    {
        // Sem tracking: o EF rastrearia o data model, não o agregado, e a
        // unit of work ainda não grava alterações.
        UserDataModel? dataModel = await context.Users
                                                .AsNoTracking()
                                                .SingleOrDefaultAsync(u => u.Id == id, cancellationToken);

        if (dataModel is null)
        {
            return null;
        }

        User user = DataModelMapper.ToAggregate(dataModel);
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
