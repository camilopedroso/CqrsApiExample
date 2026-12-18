using CqrsApiExample.Domain.Common.DomainErrors;
using CqrsApiExample.Domain.Common.Models;
using CqrsApiExample.Domain.Common.Results;
using CqrsApiExample.Domain.UserAggregate.Events;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;

namespace CqrsApiExample.Domain.UserAggregate;

/// <summary>
///     Um usuário cadastrado. É a raiz de agregado da área de usuários: os repositórios
///     o carregam e salvam por inteiro, e ele é o único objeto que levanta eventos
///     sobre usuários.
/// </summary>
/// <remarks>
///     A classe não sabe nada de persistência: o mapeamento fica em
///     <c>Infrastructure/Persistence/Configurations/UserConfiguration.cs</c>, que reutiliza as
///     constantes de tamanho máximo abaixo, e os campos de auditoria (<c>CreatedAt</c>/<c>ModifiedAt</c>)
///     são preenchidos pela infraestrutura quando o usuário é salvo.
/// </remarks>
public sealed class User : AggregateRoot
{
    // Compartilhadas com o mapeamento do EF (tamanho das colunas) e com os validators do
    // FluentValidation, para que o banco, as checagens de entrada e as invariantes abaixo nunca divirjam.
    public const int NameMaxLength = 100;
    public const int SurnameMaxLength = 100;

    // Espaço para o formato autodescritivo do hasher (algoritmo, iterações, salt, hash).
    public const int PasswordHashMaxLength = 256;

    // Privado para que Create seja a única forma de criar um usuário válido de fora da classe.
    // O EF Core também o usa para materializar usuários lidos do banco; o Id é gerado
    // por Entity (Guid v7) e sobrescrito pelo EF com o valor gravado.
    private User(string name, string surname, Email email, string passwordHash)
    {
        Name = name;
        Surname = surname;
        Email = email;
        PasswordHash = passwordHash;
    }

    // Setters privados: o estado só muda pelos métodos do próprio agregado.
    public string Name { get; private set; }
    public string Surname { get; private set; }
    // Um value object: já chega validado e normalizado (veja Email.Create).
    public Email Email { get; private set; }

    /// <summary>
    ///     A senha, com hash gerado pelo <c>IPasswordHasher</c> da Application. O domínio nunca
    ///     vê a senha em texto puro, e nada além do login lê este valor: ele não faz parte de
    ///     nenhum read model nem de nenhum evento de domínio.
    /// </summary>
    public string PasswordHash { get; private set; }

    /// <summary>
    ///     <see cref="UserRole.Member"/> para todo mundo que se cadastra: um cliente nunca escolhe
    ///     o próprio papel. Só <see cref="GrantAdmin"/> o altera.
    /// </summary>
    public UserRole Role { get; private set; } = UserRole.Member;

    /// <summary>
    /// *factory*
    ///     Cria um usuário, garantindo as invariantes do domínio, e levanta
    ///     <see cref="UserCreatedDomainEvent"/>.
    /// </summary>
    /// <param name="name">O nome, como digitado.</param>
    /// <param name="surname">O sobrenome, como digitado.</param>
    /// <param name="email">O email, como digitado; gravado sem espaços nas pontas e em minúsculas.</param>
    /// <param name="passwordHash">A senha já com hash (nunca a senha em texto puro).</param>
    /// <returns>
    ///     O novo usuário, ou todas as invariantes que falharam (não só a primeira),
    ///     como valores <see cref="Error"/> em vez de exceções.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="passwordHash"/> está vazio ou é longo demais. Isso é um bug de quem chama,
    ///     não uma entrada inválida: o cliente nunca envia um hash, então lança exceção em vez de devolver um erro.
    /// </exception>
    public static Result<User> Create(string name, string surname, string email, string passwordHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(passwordHash.Length, PasswordHashMaxLength, nameof(passwordHash));

        // Os validators da Application já checam o formato da entrada; estas checagens o
        // repetem de propósito, para que o domínio continue válido seja quem for que o chame. Os
        // códigos de erro são os mesmos, então a API responde igual seja qual for a camada que pegou o problema.
        List<Error> errors = [];

        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > NameMaxLength)
        {
            errors.Add(Errors.Users.InvalidName);
        }

        if (string.IsNullOrWhiteSpace(surname) || surname.Trim().Length > SurnameMaxLength)
        {
            errors.Add(Errors.Users.InvalidSurname);
        }

        // A regra do email mora no próprio Email: obrigatório, tamanho
        // máximo e normalização (sem espaços nas pontas, em minúsculas).
        // A unicidade não é checada aqui: ela precisa do banco
        // (ExistsByEmailAsync mais o índice único).
        Result<Email> emailResult = Email.Create(email);

        if (emailResult.IsError)
        {
            errors.AddRange(emailResult.Errors);
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        string trimmedName = name.Trim();
        string trimmedSurname = surname.Trim();

        Email validEmail = emailResult.Value;

        User user = new(trimmedName, trimmedSurname, validEmail, passwordHash);

        // O evento só é registrado no agregado: nada é enviado e ninguém é avisado ainda.
        // Quando o command handler faz o commit, a unit of work o grava no outbox na mesma
        // transação do usuário, então ele existe se e somente se o usuário foi salvo. Um background
        // service então o entrega aos handlers IDomainEventHandler<UserCreatedDomainEvent>
        // (por exemplo, o email de boas-vindas), pelo menos uma vez.
        // O evento leva os dados de que os handlers precisam, para que não tenham que carregar o usuário de novo.
        // Ele é gravado pelo nome completo do tipo: renomeá-lo, movê-lo ou mudar seu formato quebra as mensagens pendentes.
        // O email vai como texto, não como Email: o evento é um contrato
        // gravado no outbox, e um tipo do domínio no formato dele o tornaria
        // mais frágil.
        UserCreatedDomainEvent domainEvent =
            new(user.Id, user.Name, user.Surname, user.Email.Value);

        user.RaiseDomainEvent(domainEvent);

        return user;
    }

    /// <summary>
    ///     Torna o usuário um administrador. Nenhum endpoint o chama: hoje só o seed de
    ///     desenvolvimento o faz (um admin é criado por quem opera o sistema, nunca por um cliente).
    /// </summary>
    public void GrantAdmin() => Role = UserRole.Admin;
}
