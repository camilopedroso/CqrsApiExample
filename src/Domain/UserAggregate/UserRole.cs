namespace CqrsApiExample.Domain.UserAggregate;

/// <summary>O que um usuário pode fazer além dos próprios dados.</summary>
/// <remarks>
///     Gravado pelo nome (<c>Member</c>, <c>Admin</c>) e enviado pelo nome na claim <c>role</c>
///     do access token, então renomear um valor quebra as linhas gravadas e os tokens emitidos.
/// </remarks>
public enum UserRole
{
    /// <summary>Todo usuário cadastrado: lê e altera só os próprios dados.</summary>
    Member,

    /// <summary>Pode ler os dados de todos os usuários.</summary>
    Admin
}
