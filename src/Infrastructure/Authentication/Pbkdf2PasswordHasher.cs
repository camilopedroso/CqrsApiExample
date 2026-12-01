using System.Globalization;
using System.Security.Cryptography;
using CqrsApiExample.Application.Common.Interfaces.Authentication;

namespace CqrsApiExample.Infrastructure.Authentication;

/// <summary>
///     Gera o hash das senhas com PBKDF2 (HMAC-SHA512, 210.000 iterações, a recomendação da OWASP),
///     usando só a biblioteca padrão: sem o pacote Identity, para a Infrastructure manter
///     distância do ASP.NET Core.
/// </summary>
/// <remarks>
///     <para>
///         Um hash é gravado como <c>PBKDF2-SHA512.&lt;iterações&gt;.&lt;salt&gt;.&lt;hash&gt;</c>
///         (salt e hash em Base64, que nunca tem ponto). Ele se descreve sozinho, então o
///         número de iterações pode subir no futuro e os hashes antigos continuam sendo verificados
///         com o número com que foram gerados.
///     </para>
///     <para>
///         Lento de propósito (dezenas de milissegundos por chamada): é o que torna caro quebrar
///         uma tabela de hashes roubada. A comparação leva tempo constante, e um hash ausente é
///         verificado contra um hash fictício, então nem o resultado nem o tempo revelam se um
///         email tem conta.
///     </para>
/// </remarks>
internal sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    private const string Algorithm = "PBKDF2-SHA512";
    private const int Iterations = 210_000;
    private const int SaltSizeInBytes = 16;
    private const int HashSizeInBytes = 32;
    private const char Separator = '.';

    private static readonly HashAlgorithmName HashAlgorithm = HashAlgorithmName.SHA512;

    // Verificado quando não há hash gravado, para esse caminho custar tanto quanto uma checagem real.
    // Gerado no primeiro uso, com uma senha que ninguém consegue digitar (é aleatória).
    private static readonly Lazy<string> DummyHash = new(CreateDummyHash);

    public string Hash(string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltSizeInBytes);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithm, HashSizeInBytes);

        string saltText = Convert.ToBase64String(salt);
        string hashText = Convert.ToBase64String(hash);
        string iterationsText = Iterations.ToString(CultureInfo.InvariantCulture);

        string passwordHash = string.Join(Separator, Algorithm, iterationsText, saltText, hashText);

        return passwordHash;
    }

    public bool Verify(string password, string? passwordHash)
    {
        // Sem usuário (ou um usuário sem senha, como linhas criadas antes de existirem senhas):
        // faz o mesmo trabalho contra o hash fictício, e falha.
        if (string.IsNullOrEmpty(passwordHash))
        {
            _ = Verify(password, DummyHash.Value);

            return false;
        }

        bool parsed = TryParse(passwordHash, out int iterations, out byte[] salt, out byte[] expectedHash);

        if (!parsed)
        {
            return false;
        }

        byte[] actualHash = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithm, expectedHash.Length);

        // Tempo constante: uma comparação byte a byte que para no primeiro erro revelaria, pelo
        // tempo que leva, quanto do hash um atacante acertou.
        bool matches = CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);

        return matches;
    }

    private static bool TryParse(string passwordHash, out int iterations, out byte[] salt, out byte[] hash)
    {
        iterations = 0;
        salt = [];
        hash = [];

        string[] parts = passwordHash.Split(Separator);

        if (parts is not [Algorithm, var iterationsText, var saltText, var hashText])
        {
            return false;
        }

        bool validIterations = int.TryParse(iterationsText, NumberStyles.None, CultureInfo.InvariantCulture, out iterations)
                               && iterations > 0;

        if (!validIterations)
        {
            return false;
        }

        try
        {
            salt = Convert.FromBase64String(saltText);
            hash = Convert.FromBase64String(hashText);
        }
        catch (FormatException)
        {
            return false;
        }

        return salt.Length > 0 && hash.Length > 0;
    }

    private static string CreateDummyHash()
    {
        byte[] randomBytes = RandomNumberGenerator.GetBytes(SaltSizeInBytes);
        string randomPassword = Convert.ToBase64String(randomBytes);

        Pbkdf2PasswordHasher hasher = new();
        string dummyHash = hasher.Hash(randomPassword);

        return dummyHash;
    }
}
