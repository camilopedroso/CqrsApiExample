using System.Text;
using CqrsApiExample.Application.Common.Messaging;
using CqrsApiExample.Domain.Common.Results;

namespace CqrsApiExample.Application.Auth.Commands.Login;

/// <summary>Troca um email e uma senha por um access token.</summary>
/// <remarks>
///     <para>
///         O <c>AuthController</c> o monta a partir do corpo <c>LoginRequest</c> de
///         <c>POST /api/auth/login</c>. O <see cref="LoginCommandValidator" /> só checa que os dois
///         campos estão presentes; depois o <see cref="LoginCommandHandler" /> confere a senha e responde
///         com um <see cref="AccessTokenDto" />, ou com <c>Auth.InvalidCredentials</c> (401).
///     </para>
///     <para>
///         Um command, não uma query: ele emite uma credencial, uma ação com consequências, mesmo que
///         hoje não grave nada no banco. O seu handler lê o hash gravado pelo
///         <c>IUserQueries</c> (uma projeção), porque não precisa de agregado.
///     </para>
/// </remarks>
/// <param name="Email">O email com que o usuário se cadastrou, em qualquer caixa e com quaisquer espaços em volta.</param>
/// <param name="Password">A senha em texto puro. Nunca é logada (o decorator de logging só escreve o nome do request).</param>
public sealed record LoginCommand(string Email, string Password) : ICommand<Result<AccessTokenDto>>
{
    // Mantém a senha fora do ToString gerado do record (veja CreateUserCommand).
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"Email = {Email}, Password = ***");

        return true;
    }
}
