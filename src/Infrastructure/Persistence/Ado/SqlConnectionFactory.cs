using Microsoft.Data.SqlClient;

namespace CqrsApiExample.Infrastructure.Persistence.Ado;

/// <summary>
///     Abre conexões com o SQL Server para o provider ADO.NET. Cada operação
///     abre a sua própria conexão e a descarta logo em seguida; o pool de
///     conexões do SqlClient torna isso barato.
/// </summary>
internal sealed class SqlConnectionFactory(string connectionString)
{
    public async Task<SqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqlConnection(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }
}
