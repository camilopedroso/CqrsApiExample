using System.Data;
using CqrsApiExample.Application.Common.Interfaces.Persistence;
using CqrsApiExample.Domain.UserAggregate;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;
using CqrsApiExample.Infrastructure.Persistence.DataModels;
using Microsoft.Data.SqlClient;

namespace CqrsApiExample.Infrastructure.Persistence.Ado;

/// <summary>Versão ADO.NET do <c>UserRepository</c>: o mesmo contrato, com SQL escrito à mão.</summary>
/// <remarks>
///     Só lado de escrita: expõe o que os comandos usam e nunca salva. O <see cref="Add"/>
///     guarda o usuário no <see cref="AggregateChangeSet"/> do escopo, e a <see cref="AdoUnitOfWork"/>
///     o insere (com suas linhas do outbox) quando o handler do comando confirma. Usado quando
///     <c>Persistence:Provider</c> é <c>Ado</c>; a aplicação o recebe envolvido pelo
///     <c>UserRepositoryInstrumentationDecorator</c>.
/// </remarks>
internal sealed class AdoUserRepository(SqlConnectionFactory connections, AggregateChangeSet changes) : IUserRepository
{
    // As colunas de que o agregado precisa, pela chave primária. A
    // auditoria fica de fora: ela não faz parte do User.
    private const string GetByIdSql =
        $"""
         SELECT [Id], [Name], [Surname], [Email], [PasswordHash], [Role]
         FROM [{Schemas.Accounts}].[Users]
         WHERE [Id] = @Id
         """;

    // Posições das colunas em GetByIdSql: ler pelo ordinal evita a busca
    // pelo nome, então estas precisam acompanhar a lista do SELECT.
    private const int IdOrdinal = 0;
    private const int NameOrdinal = 1;
    private const int SurnameOrdinal = 2;
    private const int EmailOrdinal = 3;
    private const int PasswordHashOrdinal = 4;
    private const int RoleOrdinal = 5;

    // O EXISTS para na primeira linha encontrada (pelo índice único de Email), e o CASE
    // transforma a resposta num bit, que o SqlClient lê como bool: um valor, nenhuma linha para ler.
    // A tabela é qualificada com o schema: as tabelas nunca ficam no dbo.
    private const string ExistsByEmailSql =
        $"""
         SELECT CASE WHEN EXISTS (SELECT 1 FROM [{Schemas.Accounts}].[Users] WHERE [Email] = @Email)
                     THEN CAST(1 AS bit)
                     ELSE CAST(0 AS bit)
                END
         """;

    /// <summary>
    ///     Carrega o usuário pela chave primária e o remonta como agregado
    ///     (<see cref="DataModelMapper.ToAggregate"/>), ou <c>null</c>.
    /// </summary>
    public Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        // Uma leitura não altera nada, então repetir a tentativa inteira é seguro.
        return AdoRetry.ExecuteAsync(GetByIdOnceAsync, cancellationToken);

        async Task<User?> GetByIdOnceAsync(CancellationToken token)
        {
            // Já carregado nesta requisição: o mesmo objeto, nunca uma
            // segunda cópia (identity map).
            User? alreadyLoaded = changes.FindLoaded<User>(id);

            if (alreadyLoaded is not null)
            {
                return alreadyLoaded;
            }

            await using SqlConnection connection = await connections.OpenAsync(token);
            await using SqlCommand command = new(GetByIdSql, connection);

            SqlParameter idParameter = new("@Id", SqlDbType.UniqueIdentifier)
            {
                Value = id
            };
            command.Parameters.Add(idParameter);

            // SingleRow: no máximo uma linha, porque o id é a chave primária.
            await using SqlDataReader reader =
                await command.ExecuteReaderAsync(CommandBehavior.SingleRow, token);

            bool found = await reader.ReadAsync(token);

            if (!found)
            {
                return null;
            }

            UserDataModel dataModel = Read(reader);
            User user = DataModelMapper.ToAggregate(dataModel);

            // O data model lido fica como o original: a AdoUnitOfWork
            // compara com ele para gravar só se o usuário mudou.
            changes.Track(user, dataModel);

            return user;
        }
    }

    /// <summary>
    ///     A checagem rápida de email duplicado do <c>CreateUserCommandHandler</c>. Ela não substitui o
    ///     índice único: duas requisições concorrentes podem receber <c>false</c>, e o índice rejeita a segunda.
    /// </summary>
    public Task<bool> ExistsByEmailAsync(
        Email email, CancellationToken cancellationToken)
    {
        // Uma leitura não altera nada, então repetir a tentativa inteira depois de uma falha transitória é seguro.
        // O AdoRetry espelha o EnableRetryOnFailure do EF Core (3 retentativas, no máximo 5 s entre elas).
        return AdoRetry.ExecuteAsync(ExistsOnceAsync, cancellationToken);

        async Task<bool> ExistsOnceAsync(CancellationToken token)
        {
            // Conexão do pool, aberta para esta query e devolvida ao pool no fim.
            await using SqlConnection connection = await connections.OpenAsync(token);
            await using SqlCommand command = new(ExistsByEmailSql, connection);

            // Tipo e tamanho explícitos, iguais aos da coluna (nvarchar(256)): senão o SqlClient usaria o
            // tamanho do valor, e cada tamanho de email compilaria seu próprio plano de execução.
            SqlParameter emailParameter =
                new("@Email", SqlDbType.NVarChar, Email.MaxLength)
                {
                    Value = email.Value
                };
            command.Parameters.Add(emailParameter);

            object? scalar = await command.ExecuteScalarAsync(token);
            bool exists = (bool)scalar;

            return exists;
        }
    }

    /// <summary>
    ///     Guarda um usuário novo; nada é enviado ao banco aqui. O insert acontece em
    ///     <see cref="AdoUnitOfWork.SaveChangesAsync"/>, na mesma transação dos eventos de domínio
    ///     do usuário (outbox), como fazem <c>UserRepository.Add</c> + <c>UnitOfWork</c> com o EF Core.
    /// </summary>
    public void Add(User user)
    {
        changes.Add(user);
    }

    /// <summary>
    ///     Mapeia a linha atual para o data model, como o EF faria. Todas as
    ///     colunas lidas são NOT NULL, então não é preciso checar DBNull.
    /// </summary>
    private static UserDataModel Read(SqlDataReader reader)
    {
        // Gravado pelo nome (veja UserConfiguration); um nome que este
        // código não conhece falha aqui, de forma explícita.
        string roleName = reader.GetString(RoleOrdinal);
        UserRole role = Enum.Parse<UserRole>(roleName);

        UserDataModel dataModel = new()
        {
            Id = reader.GetGuid(IdOrdinal),
            Name = reader.GetString(NameOrdinal),
            Surname = reader.GetString(SurnameOrdinal),
            Email = reader.GetString(EmailOrdinal),
            PasswordHash = reader.GetString(PasswordHashOrdinal),
            Role = role
        };

        return dataModel;
    }
}
