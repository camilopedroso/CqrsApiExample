using CqrsApiExample.Domain.Common.Models;
using CqrsApiExample.Domain.Common.Results;
using CqrsApiExample.Domain.UserAggregate;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;

namespace CqrsApiExample.Infrastructure.Persistence.DataModels;

/// <summary>
///     Converte os agregados do domínio nos data models que são gravados, e
///     de volta. É o único lugar que conhece as duas formas.
/// </summary>
/// <remarks>
///     Onde é usado: pelas duas unit of work (EF Core e ADO.NET), na hora de
///     salvar, e pelo seed de desenvolvimento. O caminho inverso
///     (<see cref="ToAggregate"/>) é para quando um command carregar um
///     usuário do banco.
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

    /// <summary>
    ///     Remonta o <see cref="User"/> gravado, sem levantar eventos
    ///     (<see cref="User.Restore"/>).
    /// </summary>
    /// <remarks>
    ///     Os value objects passam pelo <c>Create</c> de novo: o que está
    ///     gravado já passou por ele, então a validação sempre passa.
    ///     O que acontece se uma linha não passar (por exemplo, uma regra que
    ///     ficou mais rígida depois de gravada): <c>Value</c> lança
    ///     <see cref="InvalidOperationException"/>, e a requisição vira um
    ///     500. Uma regra nova exige migrar os dados antigos antes.
    /// </remarks>
    public static User ToAggregate(UserDataModel dataModel)
    {
        Result<Name> nameResult = Name.Create(dataModel.Name);
        Result<Surname> surnameResult = Surname.Create(dataModel.Surname);
        Result<Email> emailResult = Email.Create(dataModel.Email);

        Name name = nameResult.Value;
        Surname surname = surnameResult.Value;
        Email email = emailResult.Value;

        User user = User.Restore(dataModel.Id,
                                 name,
                                 surname,
                                 email,
                                 dataModel.PasswordHash,
                                 dataModel.Role);
        return user;
    }
}
