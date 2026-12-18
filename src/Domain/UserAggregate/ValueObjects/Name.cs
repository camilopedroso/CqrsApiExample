using CqrsApiExample.Domain.Common.DomainErrors;
using CqrsApiExample.Domain.Common.Results;

namespace CqrsApiExample.Domain.UserAggregate.ValueObjects;

/// <summary>
///     O nome de um usuário, já validado e sem espaços nas pontas. Dois nomes
///     são iguais quando têm o mesmo valor.
/// </summary>
/// <remarks>
///     Por quê: concentra a regra do nome (obrigatório, tamanho máximo,
///     sem espaços nas pontas) num só lugar, como o <see cref="Email"/>.
///     Por que separado do <see cref="Surname"/>: cada um tem o seu código
///     de erro e a sua coluna, e as regras podem mudar de forma diferente.
///     Onde é usado: em <c>User.Name</c>. Na gravação, vira texto no
///     <c>UserDataModel</c> da Infrastructure.
/// </remarks>
public sealed record Name
{
    /// <summary>
    ///     O tamanho máximo, compartilhado com o mapeamento (tamanho da
    ///     coluna) e com os validators.
    /// </summary>
    public const int MaxLength = 100;

    // Privado: Create é a única porta de entrada, então não existe um Name
    // inválido. Sem setter, nem um "with" consegue trocar o valor.
    private Name(string value)
    {
        Value = value;
    }

    /// <summary>O nome sem espaços nas pontas, como é gravado no banco.</summary>
    public string Value { get; }

    /// <summary>Valida um nome como digitado e tira os espaços das pontas.</summary>
    /// <returns>
    ///     O nome, ou <c>User.InvalidName</c> quando ele está vazio ou é
    ///     longo demais (medido depois de tirar os espaços).
    /// </returns>
    public static Result<Name> Create(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Errors.Users.InvalidName;
        }

        string trimmed = value.Trim();

        if (trimmed.Length > MaxLength)
        {
            return Errors.Users.InvalidName;
        }

        Name name = new(trimmed);
        return name;
    }

    /// <summary>O próprio nome, em vez do formato padrão de record.</summary>
    public override string ToString()
    {
        return Value;
    }
}
