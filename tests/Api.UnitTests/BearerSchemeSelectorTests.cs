using CqrsApiExample.Api.Common.Authentication;
using FluentAssertions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CqrsApiExample.Api.UnitTests;

/// <summary>
///     O seletor manda para o validador do Entra ID só os tokens emitidos pelo
///     tenant configurado; todo o resto vai para o validador do token próprio.
/// </summary>
/// <remarks>
///     Os tokens destes testes não são assinados: o seletor só lê o emissor,
///     e quem verifica a assinatura é o validador escolhido.
/// </remarks>
public class BearerSchemeSelectorTests
{
    private static readonly EntraIdOptions EntraId = new()
    {
        TenantId = "11111111-1111-1111-1111-111111111111",
        ClientId = "22222222-2222-2222-2222-222222222222"
    };

    [Fact]
    [Trait("Category", "Authentication")]
    public void Select_Returns_EntraId_For_A_Token_From_The_Configured_Tenant()
    {
        // Arrange
        string header = BearerHeader(EntraId.Issuer);

        // Act
        string scheme = BearerSchemeSelector.Select(header, EntraId);

        // Assert
        scheme.Should().Be(BearerSchemeSelector.EntraIdScheme);
    }

    [Fact]
    [Trait("Category", "Authentication")]
    public void Select_Returns_Local_For_A_Token_From_Another_Issuer()
    {
        // Arrange
        string header = BearerHeader("CqrsApiExample");

        // Act
        string scheme = BearerSchemeSelector.Select(header, EntraId);

        // Assert
        scheme.Should().Be(BearerSchemeSelector.LocalScheme);
    }

    [Fact]
    [Trait("Category", "Authentication")]
    public void Select_Returns_Local_When_EntraId_Is_Not_Configured()
    {
        // Arrange
        string header = BearerHeader(EntraId.Issuer);
        EntraIdOptions notConfigured = new();

        // Act
        string scheme = BearerSchemeSelector.Select(header, notConfigured);

        // Assert
        scheme.Should().Be(BearerSchemeSelector.LocalScheme);
    }

    [Theory]
    [Trait("Category", "Authentication")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Basic dXNlcjpzZW5oYQ==")]
    [InlineData("Bearer not-a-jwt")]
    // Formato de JWT, mas as partes não são JSON em Base64.
    [InlineData("Bearer abc.def.ghi")]
    public void Select_Returns_Local_Without_A_Readable_Bearer_Token(
        string? header)
    {
        // Act
        string scheme = BearerSchemeSelector.Select(header, EntraId);

        // Assert
        scheme.Should().Be(BearerSchemeSelector.LocalScheme);
    }

    private static string BearerHeader(string issuer)
    {
        SecurityTokenDescriptor descriptor = new()
        {
            Issuer = issuer,
            Audience = EntraId.ClientId
        };

        JsonWebTokenHandler handler = new();
        string token = handler.CreateToken(descriptor);
        string header = $"Bearer {token}";

        return header;
    }
}
