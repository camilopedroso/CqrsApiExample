namespace CqrsApiExample.Application.Common.Authentication;

/// <summary>
///     Os limites de tamanho da senha que o cliente digita.
/// </summary>
/// <remarks>
///     Por quê aqui e não no <c>User</c>: o domínio nunca vê a senha, só o
///     hash, então ele não tem como aplicar estas regras.
///     Onde é usado: nos validators do cadastro e do login, e nas mensagens
///     de <see cref="PasswordErrors"/>.
/// </remarks>
public static class PasswordRules
{
    /// <summary>O menor tamanho aceito no cadastro.</summary>
    public const int MinLength = 8;

    /// <summary>
    ///     O maior tamanho aceito no cadastro e no login. Também mantém
    ///     entradas enormes longe do hasher, que é lento de propósito.
    /// </summary>
    public const int MaxLength = 128;
}
