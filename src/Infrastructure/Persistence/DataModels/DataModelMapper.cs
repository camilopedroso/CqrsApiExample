using CqrsApiExample.Domain.Common.Models;
using CqrsApiExample.Domain.UserAggregate;

namespace CqrsApiExample.Infrastructure.Persistence.DataModels;

/// <summary>
///     Converte os agregados do domínio nos data models que são gravados. É o
///     único lugar que conhece as duas formas.
/// </summary>
/// <remarks>
///     Onde é usado: pelas duas unit of work (EF Core e ADO.NET), na hora de
///     salvar, e pelo seed de desenvolvimento.
///     O caminho inverso (data model → agregado, a "reconstituição") ainda
///     não existe: nenhum command carrega um usuário do banco hoje. Quando
///     existir, ele mora aqui, e o domínio ganha um método para remontar o
///     agregado sem levantar eventos.
/// </remarks>
internal static class DataModelMapper
{
    /// <summary>
    ///     O data model de um agregado qualquer. Falha de forma explícita
    ///     para um tipo que ainda não tem data model, em vez de pular o
    ///     agregado em silêncio.
    /// </summary>
    public static AuditableDataModel ToDataModel(AggregateRoot aggregate)
    {
        if (aggregate is User user)
        {
            UserDataModel userDataModel = ToDataModel(user);
            return userDataModel;
        }

        string typeName = aggregate.GetType().Name;
        throw new NotSupportedException(
            $"Ainda não existe um data model para '{typeName}'.");
    }

    /// <summary>
    ///     Os campos de auditoria ficam vazios: quem salva os preenche.
    /// </summary>
    public static UserDataModel ToDataModel(User user)
    {
        UserDataModel dataModel = new()
        {
            Id = user.Id,
            Name = user.Name.Value,
            Surname = user.Surname.Value,
            Email = user.Email.Value,
            PasswordHash = user.PasswordHash,
            Role = user.Role
        };

        return dataModel;
    }
}
