using CqrsApiExample.Application.Auth;
using CqrsApiExample.Contracts.Auth;

namespace CqrsApiExample.Api.Common.Mapping;

public static class AuthMappings
{
    // O esquema que o cliente precisa pôr antes do token no header Authorization.
    private const string BearerTokenType = "Bearer";

    public static AccessTokenResponse ToResponse(this AccessTokenDto accessToken)
    {
        int expiresInSeconds = (int)accessToken.ExpiresIn.TotalSeconds;

        AccessTokenResponse response = new(accessToken.AccessToken, BearerTokenType, expiresInSeconds);

        return response;
    }
}
