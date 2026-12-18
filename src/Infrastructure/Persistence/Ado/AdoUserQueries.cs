using System.Data;
using CqrsApiExample.Application.Auth;
using CqrsApiExample.Application.Common.Interfaces.Persistence;
using CqrsApiExample.Application.Common.Paging;
using CqrsApiExample.Application.Users;
using CqrsApiExample.Domain.UserAggregate;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;
using Microsoft.Data.SqlClient;

namespace CqrsApiExample.Infrastructure.Persistence.Ado;

/// <summary>
///     Versão ADO.NET da <c>UserQueries</c>: lê direto de um
///     <see cref="SqlDataReader"/> para <see cref="UserDto"/>.
/// </summary>
/// <remarks>
///     Lado de leitura do CQRS: sem agregados, sem change set e sem unit of work, só linhas
///     mapeadas para read models, o equivalente ao <c>AsNoTracking().Select(...)</c> do EF Core.
///     Usada quando <c>Persistence:Provider</c> é <c>Ado</c>; a aplicação a recebe envolvida pelo
///     <c>UserQueriesInstrumentationDecorator</c>. Os resultados (colunas e ordem) precisam bater com
///     a <c>UserQueries</c>: os mesmos testes de endpoint rodam contra os dois providers.
/// </remarks>
internal sealed class AdoUserQueries(SqlConnectionFactory connections) : IUserQueries
{
    // Montada em tempo de compilação a partir de constantes. A tabela é qualificada com o schema (nunca dbo).
    private const string SelectColumns = $"SELECT [Id], [Name], [Surname], [Email] FROM [{Schemas.Accounts}].[Users]";

    // Um comando, uma ida e volta, dois result sets: a contagem total e depois a página. Os mais
    // antigos primeiro, como na UserQueries (CreatedAt é o índice clusterizado), com o Id para
    // desempatar, assim um usuário nunca aparece em duas páginas. OFFSET/FETCH é a paginação do
    // SQL Server; o EF Core gera o mesmo.
    private const string GetPageSql =
        $"""
         SELECT COUNT(*) FROM [{Schemas.Accounts}].[Users];
         {SelectColumns} ORDER BY [CreatedAt], [Id] OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
         """;

    // Usa a chave primária (não clusterizada).
    private const string GetByIdSql = $"{SelectColumns} WHERE [Id] = @Id";

    // Posições das colunas em SelectColumns: ler pelo ordinal evita a busca pelo nome a cada linha,
    // então estas precisam acompanhar a lista do SELECT.
    private const int IdOrdinal = 0;
    private const int NameOrdinal = 1;
    private const int SurnameOrdinal = 2;
    private const int EmailOrdinal = 3;

    // Só o que o login precisa, nunca o resto do usuário. Aqui o Id também é o ordinal 0.
    private const string GetCredentialsByEmailSql =
        $"SELECT [Id], [PasswordHash], [Role] FROM [{Schemas.Accounts}].[Users] WHERE [Email] = @Email";

    private const int PasswordHashOrdinal = 1;
    private const int RoleOrdinal = 2;

    public Task<PagedResult<UserDto>> GetPageAsync(int page, int pageSize, CancellationToken cancellationToken)
    {
        // Leituras não alteram nada, então repetir a tentativa inteira depois de uma falha transitória é seguro.
        return AdoRetry.ExecuteAsync(GetPageOnceAsync, cancellationToken);

        async Task<PagedResult<UserDto>> GetPageOnceAsync(CancellationToken token)
        {
            // Conexão do pool, aberta para esta query e devolvida ao pool no fim.
            await using SqlConnection connection = await connections.OpenAsync(token);
            await using SqlCommand command = new(GetPageSql, connection);

            int offset = PagedResult<UserDto>.Offset(page, pageSize);

            SqlParameter[] parameters =
            [
                new("@Offset", SqlDbType.Int) { Value = offset },
                new("@PageSize", SqlDbType.Int) { Value = pageSize }
            ];
            command.Parameters.AddRange(parameters);

            await using SqlDataReader reader = await command.ExecuteReaderAsync(token);

            // Primeiro result set: a contagem total (uma linha, uma coluna).
            await reader.ReadAsync(token);
            int totalCount = reader.GetInt32(0);

            // Segundo result set: a página em si.
            await reader.NextResultAsync(token);

            List<UserDto> users = [];

            // Lê as linhas em streaming: só uma fica no reader de cada vez.
            while (await reader.ReadAsync(token))
            {
                UserDto user = Read(reader);
                users.Add(user);
            }

            PagedResult<UserDto> result = new(users, page, pageSize, totalCount);

            return result;
        }
    }

    /// <summary>O usuário, ou <c>null</c> quando o id não existe (o handler transforma isso em User.NotFound).</summary>
    public Task<UserDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return AdoRetry.ExecuteAsync(GetByIdOnceAsync, cancellationToken);

        async Task<UserDto?> GetByIdOnceAsync(CancellationToken token)
        {
            await using SqlConnection connection = await connections.OpenAsync(token);
            await using SqlCommand command = new(GetByIdSql, connection);

            SqlParameter idParameter = new("@Id", SqlDbType.UniqueIdentifier)
            {
                Value = id
            };
            command.Parameters.Add(idParameter);

            // SingleRow avisa ao SqlClient que se espera no máximo uma linha (o id é a chave primária).
            await using SqlDataReader reader = await command.ExecuteReaderAsync(CommandBehavior.SingleRow, token);

            bool found = await reader.ReadAsync(token);

            if (!found)
            {
                return null;
            }

            UserDto user = Read(reader);

            return user;
        }
    }

    /// <summary>
    ///     A busca do login: id, hash da senha e papel do usuário com este email (normalizado),
    ///     ou <c>null</c>. Usa o índice único de Email.
    /// </summary>
    public Task<UserCredentialsDto?> GetCredentialsByEmailAsync(
        Email email, CancellationToken cancellationToken)
    {
        return AdoRetry.ExecuteAsync(GetCredentialsOnceAsync, cancellationToken);

        async Task<UserCredentialsDto?> GetCredentialsOnceAsync(CancellationToken token)
        {
            await using SqlConnection connection = await connections.OpenAsync(token);
            await using SqlCommand command = new(GetCredentialsByEmailSql, connection);

            // Com o tamanho da coluna (nvarchar(256)), para todo tamanho de email usar o mesmo plano de execução.
            SqlParameter emailParameter =
                new("@Email", SqlDbType.NVarChar, Email.MaxLength)
                {
                    Value = email.Value
                };
            command.Parameters.Add(emailParameter);

            await using SqlDataReader reader = await command.ExecuteReaderAsync(CommandBehavior.SingleRow, token);

            bool found = await reader.ReadAsync(token);

            if (!found)
            {
                return null;
            }

            Guid id = reader.GetGuid(IdOrdinal);
            string passwordHash = reader.GetString(PasswordHashOrdinal);

            // Gravado pelo nome (veja UserConfiguration); um nome que este código não conhece falha aqui, de forma explícita.
            string roleName = reader.GetString(RoleOrdinal);
            UserRole role = Enum.Parse<UserRole>(roleName);

            UserCredentialsDto credentials = new(id, passwordHash, role);

            return credentials;
        }
    }

    /// <summary>Mapeia a linha atual. Todas as colunas são NOT NULL, então não é preciso checar DBNull.</summary>
    private static UserDto Read(SqlDataReader reader)
    {
        Guid id = reader.GetGuid(IdOrdinal);
        string name = reader.GetString(NameOrdinal);
        string surname = reader.GetString(SurnameOrdinal);
        string email = reader.GetString(EmailOrdinal);

        return new UserDto(id, name, surname, email);
    }
}
