using Microsoft.Data.SqlClient;

namespace CqrsApiExample.Infrastructure.Persistence;

/// <summary>Números de erro do SQL Server aos quais a persistência reage, compartilhados pelos dois providers.</summary>
internal static class SqlServerErrors
{
    // 2601 = chave duplicada num índice único, 2627 = constraint unique/primary key.
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    // Falhas transitórias que vale a pena repetir: os principais números que o SqlServerTransientExceptionDetector
    // do EF Core repete (essa classe é API interna do EF, então o provider ADO mantém a própria lista).
    private static readonly HashSet<int> TransientErrorNumbers =
    [
        -2,    // timeout no cliente
        20,    // a instância não suporta criptografia (conexão caiu durante o login)
        64,    // conexão interrompida durante o login
        121,   // timeout de semáforo
        233,   // nenhum processo do outro lado do pipe
        1205,  // vítima de deadlock
        4060,  // não foi possível abrir o banco (por exemplo, durante um failover)
        10053, // erro na camada de transporte: conexão abortada
        10054, // erro na camada de transporte: conexão reiniciada
        10060, // timeout de rede
        40197, // Azure SQL: erro ao processar a requisição
        40501, // Azure SQL: serviço ocupado
        40613, // Azure SQL: banco indisponível
        49918, // Azure SQL: recursos insuficientes
        49919, // Azure SQL: operações demais em andamento
        49920  // Azure SQL: serviço ocupado
    ];

    public static bool IsUniqueViolation(SqlException exception) =>
        exception.Number is UniqueIndexViolation or UniqueConstraintViolation;

    public static bool IsTransient(Exception exception) => exception switch
    {
        SqlException sql => sql.Errors.Cast<SqlError>().Any(error => TransientErrorNumbers.Contains(error.Number)),
        TimeoutException => true,
        _ => false
    };
}
