using CqrsApiExample.Domain.UserAggregate;

namespace CqrsApiExample.Infrastructure.Persistence.DataModels;

/// <summary>
///     Uma linha da tabela <c>[Accounts].[Users]</c>: a forma em que um
///     <see cref="User"/> é gravado.
/// </summary>
/// <remarks>
///     Por quê: o agregado é o modelo do negócio, e esta classe é o modelo
///     do banco. Separados, um muda sem arrastar o outro: uma propriedade
///     nova no <see cref="User"/> não vira coluna sozinha, e um agregado
///     pode um dia ser gravado em mais de uma tabela.
///     Para que serve: é o que o EF Core mapeia (<c>UserConfiguration</c>) e
///     o que a <c>AdoUnitOfWork</c> insere com SQL escrito à mão.
///     Onde é montado: no <see cref="DataModelMapper"/>, a partir do
///     agregado.
///     Público só porque o <see cref="ApplicationDbContext"/> é público (os
///     testes de integração da API consultam a tabela por ele).
/// </remarks>
public sealed class UserDataModel : AuditableDataModel
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Surname { get; set; } = string.Empty;

    // O email já normalizado (Email.Value), como texto.
    public string Email { get; set; } = string.Empty;

    // A string autodescritiva do hasher, nunca a própria senha.
    public string PasswordHash { get; set; } = string.Empty;

    public UserRole Role { get; set; }

    public override bool HasSameValuesAs(AuditableDataModel other)
    {
        if (other is not UserDataModel user)
        {
            return false;
        }

        bool same = Id == user.Id
                    && Name == user.Name
                    && Surname == user.Surname
                    && Email == user.Email
                    && PasswordHash == user.PasswordHash
                    && Role == user.Role;
        return same;
    }
}
