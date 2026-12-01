namespace CqrsApiExample.Application.Common.Interfaces.Authentication;

/// <summary>
///     Transforma uma senha num hash que pode ser gravado, e confere uma senha contra ele.
/// </summary>
/// <remarks>
///     A Application só conhece esta interface; o algoritmo (PBKDF2) fica na
///     Infrastructure (<c>Pbkdf2PasswordHasher</c>). O domínio nunca vê a senha em texto puro:
///     o <c>CreateUserCommandHandler</c> gera o hash e o passa para <c>User.Create</c>.
/// </remarks>
public interface IPasswordHasher
{
    /// <summary>Gera o hash de <paramref name="password"/> com um salt aleatório novo.</summary>
    /// <returns>Uma string autodescritiva (algoritmo, custo, salt e hash) para gravar como está.</returns>
    string Hash(string password);

    /// <summary>Se <paramref name="password"/> corresponde a <paramref name="passwordHash"/>.</summary>
    /// <param name="password">O que o cliente digitou.</param>
    /// <param name="passwordHash">
    ///     O hash gravado, ou <see langword="null"/> quando não há usuário com aquele email.
    ///     Mesmo assim a checagem faz o mesmo trabalho caro e devolve <see langword="false"/>,
    ///     para que o tempo de resposta não revele se o email tem conta.
    /// </param>
    bool Verify(string password, string? passwordHash);
}
