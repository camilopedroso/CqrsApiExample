namespace CqrsApiExample.Application.Auth;

/// <summary>Um access token emitido e por quanto tempo ele vale.</summary>
/// <param name="AccessToken">O token em si (um JWT), enviado como <c>Authorization: Bearer &lt;token&gt;</c>.</param>
/// <param name="ExpiresIn">A validade a partir de agora; depois disso o cliente precisa fazer login de novo.</param>
public sealed record AccessTokenDto(string AccessToken, TimeSpan ExpiresIn);
