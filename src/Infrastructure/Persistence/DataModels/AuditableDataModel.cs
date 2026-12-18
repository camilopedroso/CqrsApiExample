namespace CqrsApiExample.Infrastructure.Persistence.DataModels;

/// <summary>
///     Base dos data models: os campos de auditoria de cada linha gravada.
/// </summary>
/// <remarks>
///     Por quê aqui e não no domínio: quando e por quem uma linha foi
///     gravada é uma questão de persistência, não uma regra de negócio.
///     Quem preenche: o <c>AuditableEntityInterceptor</c> (EF Core) e a
///     <c>AdoUnitOfWork</c> (ADO.NET), na hora de salvar.
/// </remarks>
public abstract class AuditableDataModel
{
    public DateTime CreatedAt { get; set; }
    public DateTime? ModifiedAt { get; set; }

    // Quem fez a mudança: o id do usuário autenticado, ou null quando
    // ninguém estava logado (um auto-cadastro, o seed de desenvolvimento,
    // um job em background). Só um id, sem foreign key: um registro de
    // auditoria precisa sobreviver ao que acontecer com o usuário que ele
    // cita.
    public Guid? CreatedBy { get; set; }
    public Guid? ModifiedBy { get; set; }

    /// <summary>
    ///     Se os dados de negócio (tudo menos a auditoria) são os mesmos de
    ///     <paramref name="other"/>.
    /// </summary>
    /// <remarks>
    ///     Onde é usado: na <c>AdoUnitOfWork</c>, para gravar só os agregados
    ///     carregados que mudaram. Cada data model compara as suas colunas.
    /// </remarks>
    public abstract bool HasSameValuesAs(AuditableDataModel other);

    /// <summary>
    ///     Copia a auditoria de <paramref name="source"/>.
    /// </summary>
    /// <remarks>
    ///     Por quê: um data model montado a partir do agregado vem com a
    ///     auditoria vazia, porque o agregado não a conhece. Sem esta cópia,
    ///     a unit of work do EF apagaria o CreatedAt gravado ao copiar os
    ///     valores para a linha rastreada.
    /// </remarks>
    public void CopyAuditFrom(AuditableDataModel source)
    {
        CreatedAt = source.CreatedAt;
        CreatedBy = source.CreatedBy;
        ModifiedAt = source.ModifiedAt;
        ModifiedBy = source.ModifiedBy;
    }
}
