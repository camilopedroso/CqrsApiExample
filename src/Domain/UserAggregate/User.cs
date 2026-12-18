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
///     A classe não sabe nada de persistência: o que é gravado é o
///     <c>UserDataModel</c> da Infrastructure, montado a partir deste
///     agregado pelo <c>DataModelMapper</c>. A tabela pode mudar sem mexer
///     aqui, e um agregado pode um dia vir de mais de uma tabela.
///     O mapeamento reutiliza as constantes de tamanho máximo deste agregado
///     e dos seus value objects (<see cref="Name"/>, <see cref="Surname"/>,
///     <see cref="Email"/>).
/// </remarks>
public sealed class User : AggregateRoot
{
    // Espaço para o formato autodescritivo do hasher (algoritmo, iterações, salt, hash).
    public const int PasswordHashMaxLength = 256;

    // Privado para que Create seja a única forma de criar um usuário válido
    // de fora da classe. O Id é gerado por Entity (Guid v7).
    private User(Name name, Surname surname, Email email, string passwordHash)
    {
        Name = name;
        Surname = surname;
        Email = email;
        PasswordHash = passwordHash;
    }

    // Usado só por Restore: um usuário que já existe, com o Id e o papel
    // gravados.
    private User(Guid id,
                 Name name,
                 Surname surname,
                 Email email,
                 string passwordHash,
                 UserRole role) : base(id)
    {
        Name = name;
        Surname = surname;
        Email = email;
        PasswordHash = passwordHash;
        Role = role;
    }

    // Setters privados: o estado só muda pelos métodos do próprio agregado.
    // Value objects: já chegam validados e normalizados (veja Create).
    public Name Name { get; private set; }
    public Surname Surname { get; private set; }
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

        // Cada regra mora no seu value object. Os três são criados antes de
        // checar qualquer erro, para a resposta trazer todos os campos
        // inválidos de uma vez, não só o primeiro.
        Result<Name> nameResult = Name.Create(name);
        Result<Surname> surnameResult = Surname.Create(surname);

        if (nameResult.IsError)
        {
            errors.AddRange(nameResult.Errors);
        }

        if (surnameResult.IsError)
        {
            errors.AddRange(surnameResult.Errors);
        }

        // O email também é normalizado: obrigatório, tamanho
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

        Name validName = nameResult.Value;
        Surname validSurname = surnameResult.Value;
        Email validEmail = emailResult.Value;

        User user = new(validName, validSurname, validEmail, passwordHash);

        // O evento só é registrado no agregado: nada é enviado e ninguém é avisado ainda.
        // Quando o command handler faz o commit, a unit of work o grava no outbox na mesma
        // transação do usuário, então ele existe se e somente se o usuário foi salvo. Um background
        // service então o entrega aos handlers IDomainEventHandler<UserCreatedDomainEvent>
        // (por exemplo, o email de boas-vindas), pelo menos uma vez.
        // O evento leva os dados de que os handlers precisam, para que não tenham que carregar o usuário de novo.
        // Ele é gravado pelo nome completo do tipo: renomeá-lo, movê-lo ou mudar seu formato quebra as mensagens pendentes.
        // Os valores vão como texto, não como value objects: o evento é um
        // contrato gravado no outbox, e um tipo do domínio no formato dele o
        // tornaria mais frágil.
        UserCreatedDomainEvent domainEvent = new(
            user.Id, user.Name.Value, user.Surname.Value, user.Email.Value);

        user.RaiseDomainEvent(domainEvent);

        return user;
    }

    /// <summary>
    ///     Remonta um usuário que já existe, a partir do que foi gravado (a
    ///     "reconstituição").
    /// </summary>
    /// <remarks>
    ///     Por quê é diferente de <see cref="Create"/>: o usuário não está
    ///     nascendo agora, então nenhum evento é levantado (senão o email de
    ///     boas-vindas seria enviado a cada leitura), e o Id é o gravado.
    ///     Para que serve: os value objects já chegam validados, então as
    ///     invariantes continuam valendo.
    ///     Onde é usado: no <c>DataModelMapper.ToAggregate</c> da
    ///     Infrastructure, quando um command carrega um usuário.
    /// </remarks>
    /// <exception cref="ArgumentException">
    ///     <paramref name="id"/> é <see cref="Guid.Empty"/> ou
    ///     <paramref name="passwordHash"/> está vazio: um bug de quem chama.
    /// </exception>
    public static User Restore(Guid id,
                               Name name,
                               Surname surname,
                               Email email,
                               string passwordHash,
                               UserRole role)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);

        User user = new(id, name, surname, email, passwordHash, role);
        return user;
    }

    /// <summary>
    ///     Troca o nome e o sobrenome, garantindo as mesmas invariantes de
    ///     <see cref="Create"/>.
    /// </summary>
    /// <remarks>
    ///     Por quê os dois juntos: são uma única operação para quem usa a API
    ///     ("mudar meu nome"), e um erro em qualquer um não muda nenhum.
    ///     O que devolve: o próprio usuário quando dá certo, porque o
    ///     <see cref="Result{TValue}"/> sempre carrega um valor; ou todos os
    ///     erros, e então nada muda.
    ///     Onde é usado: no <c>ChangeUserNameCommandHandler</c>, num usuário
    ///     carregado pelo repositório; a unit of work grava a mudança.
    /// </remarks>
    /// <param name="name">O novo nome, como digitado.</param>
    /// <param name="surname">O novo sobrenome, como digitado.</param>
    public Result<User> ChangeName(string name, string surname)
    {
        List<Error> errors = [];

        // Os dois são criados antes de checar os erros, para a resposta
        // trazer os dois campos inválidos de uma vez, como no Create.
        Result<Name> nameResult = Name.Create(name);
        Result<Surname> surnameResult = Surname.Create(surname);

        if (nameResult.IsError)
        {
            errors.AddRange(nameResult.Errors);
        }

        if (surnameResult.IsError)
        {
            errors.AddRange(surnameResult.Errors);
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        Name = nameResult.Value;
        Surname = surnameResult.Value;

        return this;
    }

    /// <summary>
    ///     Torna o usuário um administrador. Nenhum endpoint o chama: hoje só o seed de
    ///     desenvolvimento o faz (um admin é criado por quem opera o sistema, nunca por um cliente).
    /// </summary>
    public void GrantAdmin() => Role = UserRole.Admin;
}
