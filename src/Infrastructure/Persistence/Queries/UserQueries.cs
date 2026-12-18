using CqrsApiExample.Application.Auth;
using CqrsApiExample.Application.Common.Interfaces.Persistence;
using CqrsApiExample.Application.Common.Paging;
using CqrsApiExample.Application.Users;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace CqrsApiExample.Infrastructure.Persistence.Queries;

/// <summary>
///     Projeta direto para <see cref="UserDto"/>: só as colunas necessárias
///     são selecionadas, e nada é rastreado pelo change tracker.
/// </summary>
/// <remarks>
///     Lê os <c>UserDataModel</c> (a tabela), nunca o agregado: o lado de
///     leitura não passa pelo domínio.
/// </remarks>
internal sealed class UserQueries(ApplicationDbContext context) : IUserQueries
{
    // Duas idas e voltas (COUNT e depois a página). O Id desempata usuários criados no mesmo
    // instante, para um usuário nunca aparecer em duas páginas nem em nenhuma.
    public async Task<PagedResult<UserDto>> GetPageAsync(int page, int pageSize, CancellationToken cancellationToken)
    {
        int totalCount = await context.Users.CountAsync(cancellationToken);

        int offset = PagedResult<UserDto>.Offset(page, pageSize);

        List<UserDto> users = await context.Users
                                           .AsNoTracking()
                                           .OrderBy(u => u.CreatedAt)
                                           .ThenBy(u => u.Id)
                                           .Skip(offset)
                                           .Take(pageSize)
                                           .Select(u => new UserDto(u.Id, u.Name, u.Surname, u.Email))
                                           .ToListAsync(cancellationToken);

        PagedResult<UserDto> result = new(users, page, pageSize, totalCount);

        return result;
    }

    public Task<UserDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return context.Users
                      .AsNoTracking()
                      .Where(u => u.Id == id)
                      .Select(u => new UserDto(u.Id, u.Name, u.Surname, u.Email))
                      .SingleOrDefaultAsync(cancellationToken);
    }

    // Usa o índice único de Email; seleciona só as colunas de que o login precisa.
    public Task<UserCredentialsDto?> GetCredentialsByEmailAsync(
        Email email, CancellationToken cancellationToken)
    {
        // A tabela guarda o texto normalizado, o mesmo que Email.Value.
        string emailValue = email.Value;
        return context.Users
                      .AsNoTracking()
                      .Where(u => u.Email == emailValue)
                      .Select(u => new UserCredentialsDto(u.Id, u.PasswordHash, u.Role))
                      .SingleOrDefaultAsync(cancellationToken);
    }
}
