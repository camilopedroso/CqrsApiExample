namespace CqrsApiExample.Infrastructure.Persistence;

/// <summary>Qual implementação de acesso a dados atende as abstrações de persistência.</summary>
internal enum PersistenceProvider
{
    /// <summary>EF Core: change tracker, LINQ, interceptors (o padrão).</summary>
    EfCore,

    /// <summary>ADO.NET puro (Microsoft.Data.SqlClient): SQL escrito à mão.</summary>
    Ado
}

/// <summary>
///     Lida da seção de configuração <c>Persistence</c>, por exemplo
///     <c>"Persistence": { "Provider": "Ado" }</c> ou a variável de ambiente
///     <c>Persistence__Provider=Ado</c>. Os dois providers usam o mesmo banco e o mesmo
///     schema; nos dois casos, o schema pertence às migrations do EF Core.
/// </summary>
internal sealed class PersistenceOptions
{
    public const string SectionName = "Persistence";

    public PersistenceProvider Provider { get; set; } = PersistenceProvider.EfCore;
}
