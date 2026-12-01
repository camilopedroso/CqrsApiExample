namespace CqrsApiExample.Infrastructure.Persistence;

/// <summary>
///     Os schemas do banco. Toda tabela diz o seu schema na própria configuração
///     (<c>ToTable(name, schema)</c>); nada vai para o <c>dbo</c>, que só guarda o
///     <c>__EFMigrationsHistory</c> do EF. SQL escrito à mão precisa qualificar as tabelas
///     com estes schemas, porque um valor interpolado no <c>FromSql</c> vira um
///     parâmetro, não um identificador.
/// </summary>
internal static class Schemas
{
    /// <summary>Contas de usuário: o domínio de usuários.</summary>
    public const string Accounts = "Accounts";

    /// <summary>Infraestrutura de mensageria compartilhada por todas as áreas (outbox transacional).</summary>
    public const string Messaging = "Messaging";
}
