using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CqrsApiExample.Contracts.Auth;
using CqrsApiExample.Contracts.Common;
using CqrsApiExample.Contracts.User;
using CqrsApiExample.Infrastructure.Data;
using FluentAssertions;

namespace CqrsApiExample.Api.IntegrationTests;

/// <summary>
///     A API inteira com um login de banco que só pode ler e gravar linhas (como em Development
///     e no Docker Compose): todas as funcionalidades, incluindo o outbox, funcionam sem direitos de DDL.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class LeastPrivilegeTests(ApiFixture api)
{
    [Fact]
    [Trait("Category", "Integration")]
    public async Task Api_Works_End_To_End_On_The_Least_Privilege_Login()
    {
        // Arrange: a inicialização aplica as migrations e o seed como sa, depois cria o login da aplicação
        await using var factory = api.CreateLeastPrivilegeFactory();
        using var client = factory.CreateClient();
        var email = $"user-{Guid.NewGuid():N}@doe.com";

        // Act: cadastro (insert + linha do outbox), login (leitura), listagem como a administradora do seed
        var registration = await client.PostAsJsonAsync("/api/users", new CreateUserRequest("John", "Doe", email, "password123"));
        var login = await client.PostAsJsonAsync("/api/auth/login",
                                                 new LoginRequest("jane.doe@example.com", DbInitializer.SeedUserPassword));
        var token = await login.Content.ReadFromJsonAsync<AccessTokenResponse>();

        using var listRequest = new HttpRequestMessage(HttpMethod.Get, "/api/users?pageSize=100");
        listRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token!.AccessToken);
        var list = await client.SendAsync(listRequest);

        // Assert
        registration.StatusCode.Should().Be(HttpStatusCode.Created);
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        (await list.Content.ReadFromJsonAsync<PagedResponse<UserResponse>>())!.Items
            .Should().Contain(user => user.Email == email);

        // O processor do outbox (UPDATE ... OUTPUT em Messaging) também roda com esse login.
        await Eventually.AssertAsync(() => factory.Emails.Sent.Should().Contain(sent => sent.To == email));
    }
}
