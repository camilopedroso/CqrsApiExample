using System.Data;
using CqrsApiExample.Application.Common.Interfaces.Persistence;
using CqrsApiExample.Domain.UserAggregate;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;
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
}
