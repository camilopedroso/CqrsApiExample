using System.Data;
using CqrsApiExample.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;

namespace CqrsApiExample.Infrastructure.Data;

/// <summary>
///     Só em Development: garante que o login de <c>ConnectionStrings:Database</c> existe e é
///     membro de <see cref="DatabaseRoles.Application"/>, para a API rodar com privilégio mínimo
///     num container novo sem nenhum passo manual.
/// </summary>
/// <remarks>
///     <para>
///         Roda pela conexão das migrations (<c>ConnectionStrings:Migrations</c>, o login <c>sa</c>
///         em Development) logo depois das migrations, porque criar um login exige direitos de
///         servidor que a própria API não pode ter. Fora de Development, um DBA ou o deploy cria
///         o login uma vez e adiciona o usuário dele ao papel; nada aqui roda.
///     </para>
///     <para>
///         É pulado quando a API conecta com o mesmo login das migrations (como os testes fazem com
///         <c>sa</c>) ou com segurança integrada (não há login para criar). Um login existente mantém
///         a senha: isto nunca muda credenciais, só completa o que falta.
///     </para>
/// </remarks>
internal static class DevelopmentDatabaseLogin
{
    // Nomes de login e de usuário não podem ser parâmetros em DDL, então o comando é montado dentro do
    // SQL Server com QUOTENAME (colchetes para nomes, aspas para a senha): os valores nunca viram sintaxe SQL.
    private const string EnsureLoginSql =
        """
        IF SUSER_ID(@login) IS NULL
        BEGIN
            DECLARE @createLogin nvarchar(max) =
                N'CREATE LOGIN ' + QUOTENAME(@login) + N' WITH PASSWORD = ' + QUOTENAME(@password, '''') +
                N', DEFAULT_DATABASE = ' + QUOTENAME(DB_NAME()) + N', CHECK_POLICY = ON;';
            EXEC (@createLogin);
        END;

        IF DATABASE_PRINCIPAL_ID(@login) IS NULL
        BEGIN
            DECLARE @createUser nvarchar(max) = N'CREATE USER ' + QUOTENAME(@login) + N' FOR LOGIN ' + QUOTENAME(@login) + N';';
            EXEC (@createUser);
        END;

        IF IS_ROLEMEMBER(@role, @login) = 0
        BEGIN
            DECLARE @addMember nvarchar(max) = N'ALTER ROLE ' + QUOTENAME(@role) + N' ADD MEMBER ' + QUOTENAME(@login) + N';';
            EXEC (@addMember);
        END;
        """;

    public static async Task EnsureAsync(string migrationsConnectionString,
                                         string applicationConnectionString,
                                         CancellationToken cancellationToken)
    {
        SqlConnectionStringBuilder migrations = new(migrationsConnectionString);
        SqlConnectionStringBuilder application = new(applicationConnectionString);

        bool hasOwnLogin = !application.IntegratedSecurity
                           && !string.IsNullOrEmpty(application.UserID)
                           && !string.Equals(application.UserID, migrations.UserID, StringComparison.OrdinalIgnoreCase);

        if (!hasOwnLogin)
        {
            return;
        }

        // Conectado ao banco da aplicação com o login das migrations, para CREATE USER e
        // ALTER ROLE valerem ali (CREATE LOGIN vale para o servidor todo, onde quer que rode).
        await using SqlConnection connection = new(migrationsConnectionString);
        await connection.OpenAsync(cancellationToken);

        await using SqlCommand command = new(EnsureLoginSql, connection);

        SqlParameter[] parameters =
        [
            new("@login", SqlDbType.NVarChar, 128) { Value = application.UserID },
            new("@password", SqlDbType.NVarChar, 128) { Value = application.Password },
            new("@role", SqlDbType.NVarChar, 128) { Value = DatabaseRoles.Application }
        ];
        command.Parameters.AddRange(parameters);

        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
