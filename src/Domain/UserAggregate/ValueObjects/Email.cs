using CqrsApiExample.Domain.Common.DomainErrors;
using CqrsApiExample.Domain.Common.Results;

namespace CqrsApiExample.Domain.UserAggregate.ValueObjects;

/// <summary>
///     Um endereço de email já validado e normalizado (sem espaços nas pontas
///     e em minúsculas). Dois emails são iguais quando têm o mesmo valor.
/// </summary>
/// <remarks>
///     Por quê: antes o email era uma <c>string</c>, e quem buscava um
///     usuário precisava lembrar de chamar <c>User.NormalizeEmail</c>. Agora
///     um <see cref="Email"/> só existe normalizado, então esquecer é
///     impossível.
///     Para que serve: concentra a regra do email (obrigatório, tamanho
///     máximo, normalização) num só lugar.
///     Onde é usado: em <c>User.Email</c>, no login e nas buscas por email
///     dos repositórios e das queries. O EF o grava como texto na coluna
///     <c>Email</c> (um value converter no <c>UserConfiguration</c>).
/// </remarks>
public sealed record Email : IComparable<Email>
{
    /// <summary>
    ///     O tamanho máximo, compartilhado com o mapeamento (tamanho da
    ///     coluna) e com os validators.
    /// </summary>
    public const int MaxLength = 256;

    // Privado: Create é a única porta de entrada, então não existe um Email
    // inválido. Sem setter, nem um "with" consegue trocar o valor.
    private Email(string value)
    {
        Value = value;
    }

    /// <summary>O endereço normalizado, como é gravado no banco.</summary>
    public string Value { get; }

    /// <summary>
    ///     Valida e normaliza um email como digitado.
    /// </summary>
    /// <returns>
    ///     O email, ou <c>User.InvalidEmail</c> quando ele está vazio ou é
    ///     longo demais. O formato (o '@') é checado só pelo validator.
    /// </returns>
    public static Result<Email> Create(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Errors.Users.InvalidEmail;
        }

        // Minúsculas para que o índice único trate "A@x.com" e "a@x.com"
        // como o mesmo endereço.
        string normalized = value.Trim().ToLowerInvariant();

        if (normalized.Length > MaxLength)
        {
            return Errors.Users.InvalidEmail;
        }

        Email email = new(normalized);
        return email;
    }

    /// <summary>
    ///     Ordena pelo valor. O EF Core exige isto de um tipo usado num
    ///     índice único, para ordenar os comandos de um SaveChanges.
    /// </summary>
    public int CompareTo(Email? other)
    {
        int comparison = string.CompareOrdinal(Value, other?.Value);
        return comparison;
    }

    /// <summary>O próprio endereço, em vez do formato padrão de record.</summary>
    public override string ToString()
    {
        return Value;
    }
}
