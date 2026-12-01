namespace CqrsApiExample.Contracts.Auth;

/// <summary>
///     Os campos de uma resposta de token OAuth 2.0 (RFC 6749, seção 5.1), nomeados no
///     camelCase desta API em vez do snake_case do OAuth.
/// </summary>
/// <param name="AccessToken">Envie-o como <c>Authorization: Bearer &lt;accessToken&gt;</c>.</param>
/// <param name="TokenType">Sempre <c>Bearer</c>.</param>
/// <param name="ExpiresIn">Segundos até o token expirar.</param>
public record AccessTokenResponse(string AccessToken,
                                  string TokenType,
                                  int ExpiresIn);
