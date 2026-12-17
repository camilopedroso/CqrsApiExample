// ============================================================================
// Dá à identidade gerenciada da API acesso ao banco, com o papel de menor
// privilégio que a migration AddApplicationRole cria (cqrs_api_app_role:
// SELECT/INSERT/UPDATE/DELETE nos schemas Accounts e Messaging, sem DDL).
//
// Uso (da raiz do repositório, depois das migrations):
//   dotnet run infra/grant-app-identity.cs -- <servidor> <banco> <identidade>
//
// Por quê um script: o nome da identidade muda por ambiente, então não pode
// ficar numa migration. Em Development, quem faz o equivalente é o
// DevelopmentDatabaseLogin (com login e senha); aqui não há senha.
// Quem roda: o administrador Entra do SQL, autenticado pela Azure CLI
// ("az login"): "Active Directory Default" usa essa credencial.
// Pode rodar de novo: só cria o que falta.
// ============================================================================

#:project ../src/Infrastructure/CqrsApiExample.Infrastructure.csproj

using Microsoft.Data.SqlClient;

const string applicationRole = "cqrs_api_app_role";

if (args.Length != 3)
{
    Console.Error.WriteLine(
        "Uso: dotnet run infra/grant-app-identity.cs -- " +
        "<servidor> <banco> <identidade>");
    return 1;
}

string server = args[0];
string database = args[1];
string identityName = args[2];

// Para que serve cada parte:
// - Active Directory Default: entra com a conta do "az login";
// - Encrypt: o Azure SQL exige conexão criptografada.
SqlConnectionStringBuilder builder = new()
{
    DataSource = $"tcp:{server},1433",
    InitialCatalog = database,
    Authentication = SqlAuthenticationMethod.ActiveDirectoryDefault,
    Encrypt = SqlConnectionEncryptOption.Mandatory
};
string connectionString = builder.ConnectionString;

// O usuário tem o nome da identidade gerenciada (no Entra ID). QUOTENAME
// protege o nome dentro do SQL dinâmico (CREATE USER não aceita parâmetro).
// FROM EXTERNAL PROVIDER: o usuário vem do Entra ID, sem senha.
// Cada comando vai antes para uma variável: o EXEC (...) só aceita
// literais e variáveis, não chamadas de função como QUOTENAME.
const string sql = """
    DECLARE @createUser nvarchar(400) =
        N'CREATE USER ' + QUOTENAME(@identity) + N' FROM EXTERNAL PROVIDER;';
    DECLARE @addMember nvarchar(400) =
        N'ALTER ROLE ' + QUOTENAME(@role)
        + N' ADD MEMBER ' + QUOTENAME(@identity) + N';';

    IF DATABASE_PRINCIPAL_ID(@identity) IS NULL
        EXEC (@createUser);

    IF IS_ROLEMEMBER(@role, @identity) = 0
        EXEC (@addMember);
    """;

await using SqlConnection connection = new(connectionString);
await connection.OpenAsync();

await using SqlCommand command = new(sql, connection);
command.Parameters.Add("@identity", System.Data.SqlDbType.NVarChar, 128)
       .Value = identityName;
command.Parameters.Add("@role", System.Data.SqlDbType.NVarChar, 128)
       .Value = applicationRole;

await command.ExecuteNonQueryAsync();

Console.WriteLine(
    $"'{identityName}' é membro de {applicationRole} em {database}.");
return 0;
