using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using CqrsApiExample.Api.Common.Errors;
using CqrsApiExample.Contracts.Common;
using CqrsApiExample.Contracts.User;
using CqrsApiExample.Domain.Common.DomainErrors;
using CqrsApiExample.Domain.UserAggregate;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;
using CqrsApiExample.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CqrsApiExample.Api.IntegrationTests;

/// <summary>O contrato HTTP com o provider de persistência padrão (EF Core).</summary>
[Collection(ApiCollection.Name)]
public sealed class UsersEndpointsTests(ApiFixture api) : UsersEndpointsContract(api.Factory);

/// <summary>
///     O mesmo contrato HTTP com <c>Persistence:Provider=Ado</c>: trocar o
///     provider não pode mudar nenhum status code, código de erro ou efeito colateral.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AdoUsersEndpointsTests(ApiFixture api) : UsersEndpointsContract(api.AdoFactory);

/// <summary>
///     Trava o contrato HTTP de ponta a ponta: status codes, content types,
///     códigos de erro e efeitos colaterais. Os testes dividem uma API e um banco, então cada
///     um usa os próprios endereços de email. Roda uma vez por provider de persistência.
/// </summary>
public abstract class UsersEndpointsContract(ApiFactory factory)
{
    private readonly ApiFactory _factory = factory;
    // Um administrador: listar usuários exige um. As regras para membros estão no UserAuthorizationTests.
    private readonly HttpClient _client = factory.CreateAuthenticatedClient(role: UserRole.Admin);

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetUsers_Returns_The_First_Page_With_The_Seeded_User_As_Json()
    {
        // Act
        var response = await _client.GetAsync("/api/users");

        // Assert: a usuária do seed é a mais antiga, então abre a primeira página
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/json");
        var page = await response.Content.ReadFromJsonAsync<PagedResponse<UserResponse>>();
        page!.Page.Should().Be(1);
        page.PageSize.Should().Be(20);
        page.Items.First().Email.Should().Be("jane.doe@example.com");
        page.TotalCount.Should().BeGreaterThanOrEqualTo(page.Items.Count);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetUsers_Pages_Through_Every_User_Once()
    {
        // Arrange: existem pelo menos três usuários (o seed mais dois)
        await _client.PostAsJsonAsync("/api/users", new CreateUserRequest("John", "Doe", NewEmail(), "password123"));
        await _client.PostAsJsonAsync("/api/users", new CreateUserRequest("John", "Doe", NewEmail(), "password123"));

        // Act: percorre todas as páginas, um usuário por página
        var first = await _client.GetFromJsonAsync<PagedResponse<UserResponse>>("/api/users?page=1&pageSize=1");
        List<Guid> seen = [];
        for (var page = 1; page <= first!.TotalPages; page++)
        {
            var current = await _client.GetFromJsonAsync<PagedResponse<UserResponse>>($"/api/users?page={page}&pageSize=1");
            seen.AddRange(current!.Items.Select(user => user.Id));
        }

        // Assert: cada usuário aparece exatamente uma vez, na ordem de criação
        first.TotalPages.Should().Be(first.TotalCount);
        seen.Should().OnlyHaveUniqueItems().And.HaveCountGreaterThanOrEqualTo(first.TotalCount);
        var pastTheEnd = await _client.GetFromJsonAsync<PagedResponse<UserResponse>>($"/api/users?page={first.TotalPages + 1}&pageSize=1");
        pastTheEnd!.Items.Should().BeEmpty();
    }

    [Theory]
    [Trait("Category", "Integration")]
    [InlineData("page=0", "Paging.InvalidPage")]
    [InlineData("pageSize=0", "Paging.InvalidPageSize")]
    [InlineData("pageSize=101", "Paging.InvalidPageSize")]
    [InlineData("page=abc", "Request.Invalid")]
    public async Task GetUsers_Returns_400_For_Paging_Out_Of_Range(string query, string expectedCode)
    {
        // Act
        var response = await _client.GetAsync($"/api/users?{query}");

        // Assert
        await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, expectedCode);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task CreateUser_Returns_201_With_Location_Normalizes_Data_And_Sends_Welcome_Email()
    {
        // Arrange
        var email = NewEmail();

        // Act
        var response = await _client.PostAsJsonAsync("/api/users",
                                                      new CreateUserRequest(" John ", "Doe", email.ToUpperInvariant(), "password123"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<UserResponse>();
        created!.Name.Should().Be("John");
        created.Email.Should().Be(email);
        response.Headers.Location!.AbsolutePath.Should().BeEquivalentTo($"/api/Users/{created.Id}");

        var fetched = await _client.GetFromJsonAsync<UserResponse>(response.Headers.Location);
        fetched.Should().Be(created);

        // Enviado pelo outbox em segundo plano, pouco depois da resposta.
        await Eventually.AssertAsync(() =>
            _factory.Emails.Sent.Should().ContainSingle(sent => sent.To == email)
                    .Which.Subject.Should().Be("Boas-vindas!"));
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Welcome_Email_Is_Retried_Until_The_Email_Service_Works()
    {
        // Arrange: o serviço de email falha duas vezes para este endereço
        var email = NewEmail();
        _factory.Emails.FailFor(email, times: 2);

        // Act
        var response = await _client.PostAsJsonAsync("/api/users", new CreateUserRequest("John", "Doe", email, "password123"));

        // Assert: o usuário é criado na hora; o email chega depois das retentativas
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        await Eventually.AssertAsync(() =>
            _factory.Emails.Sent.Should().ContainSingle(sent => sent.To == email));
        _factory.Emails.FailedAttempts(email).Should().Be(2);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task CreateUser_Returns_409_For_Duplicate_Email_Ignoring_Case_Without_Second_Email()
    {
        // Arrange
        var email = NewEmail();
        (await _client.PostAsJsonAsync("/api/users", new CreateUserRequest("John", "Doe", email, "password123")))
            .StatusCode.Should().Be(HttpStatusCode.Created);

        // Act
        var response = await _client.PostAsJsonAsync("/api/users",
                                                      new CreateUserRequest("Johnny", "Doe", email.ToUpperInvariant(), "password123"));

        // Assert
        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, "User.DuplicateEmail");
        problem.GetProperty("type").GetString().Should().Be("User.DuplicateEmail");
        await ExactlyOneEmailAsync(email);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task CreateUser_Concurrent_Requests_With_Same_Email_Create_Exactly_One_User()
    {
        // Arrange
        var email = NewEmail();

        // Act
        var responses = await Task.WhenAll(Enumerable.Range(1, 10).Select(i =>
            _client.PostAsJsonAsync("/api/users", new CreateUserRequest($"Racer{i}", "Doe", email, "password123"))));

        // Assert: o índice único transforma os perdedores em 409, nunca em 500
        responses.Select(response => response.StatusCode).Should()
                 .ContainSingle(status => status == HttpStatusCode.Created)
                 .And.OnlyContain(status => status == HttpStatusCode.Created || status == HttpStatusCode.Conflict);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        // A tabela guarda o email normalizado (Email.Value).
        Email normalized = Email.Create(email).Value;
        string storedEmail = normalized.Value;
        (await context.Users.CountAsync(user => user.Email == storedEmail)).Should().Be(1);
        await ExactlyOneEmailAsync(email);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task CreateUser_Returns_400_Grouped_By_Field_With_Error_Codes()
    {
        // Act
        var response = await _client.PostAsJsonAsync("/api/users", new CreateUserRequest("", "Doe", "not-an-email", "password123"));

        // Assert
        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest,
                                                          "User.InvalidName", "User.InvalidEmail");
        var errors = problem.GetProperty("errors");
        errors.GetProperty("Name")[0].GetString().Should().Be(Errors.Users.InvalidName.Description);
        errors.GetProperty("Email")[0].GetString().Should().Be(Errors.Users.InvalidEmail.Description);
    }

    [Theory]
    [Trait("Category", "Integration")]
    [InlineData("""{ "name": "John", "email": "missing@doe.com", "password": "password123" }""", "User.InvalidSurname")]
    [InlineData("""{ "name": "John", "surname": null, "email": "null@doe.com", "password": "password123" }""", "User.InvalidSurname")]
    [InlineData("""{ "name": """, "Request.Invalid")]
    public async Task CreateUser_Returns_400_For_Missing_Null_Or_Unreadable_Input(string body, string expectedCode)
    {
        // Act
        var response = await _client.PostAsync("/api/users",
                                               new StringContent(body, Encoding.UTF8, "application/json"));

        // Assert
        await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, expectedCode);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ChangeUserName_Returns_200_And_Saves_The_Trimmed_Name()
    {
        // Arrange
        var create = await _client.PostAsJsonAsync("/api/users",
                                                    new CreateUserRequest("John", "Doe", NewEmail(), "password123"));
        var created = await create.Content.ReadFromJsonAsync<UserResponse>();

        // Act
        var response = await _client.PutAsJsonAsync($"/api/users/{created!.Id}/name",
                                                     new ChangeUserNameRequest(" Johnny ", "Smith"));

        // Assert: a resposta e uma leitura nova trazem o nome gravado
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var changed = await response.Content.ReadFromJsonAsync<UserResponse>();
        changed.Should().Be(created with { Name = "Johnny", Surname = "Smith" });

        var fetched = await _client.GetFromJsonAsync<UserResponse>($"/api/users/{created.Id}");
        fetched.Should().Be(changed);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ChangeUserName_Returns_404_Or_400_Like_The_Other_Endpoints()
    {
        // Act
        var missing = await _client.PutAsJsonAsync($"/api/users/{Guid.NewGuid()}/name",
                                                    new ChangeUserNameRequest("Johnny", "Smith"));
        var invalid = await _client.PutAsJsonAsync($"/api/users/{Guid.NewGuid()}/name",
                                                    new ChangeUserNameRequest("", " "));

        // Assert: a validação roda antes do handler, então o 400 vem mesmo
        // para um id que não existe
        await missing.ShouldBeProblemAsync(HttpStatusCode.NotFound, "User.NotFound");
        await invalid.ShouldBeProblemAsync(HttpStatusCode.BadRequest,
                                           "User.InvalidName", "User.InvalidSurname");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetUser_Returns_404_When_User_Does_Not_Exist()
    {
        // Act
        var response = await _client.GetAsync($"/api/users/{Guid.NewGuid()}");

        // Assert
        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, "User.NotFound");
        problem.GetProperty("title").GetString().Should().Be("Usuário não encontrado.");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetUser_Returns_400_For_Empty_Guid()
    {
        // Act
        var response = await _client.GetAsync($"/api/users/{Guid.Empty}");

        // Assert
        await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "User.InvalidId");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetUser_Returns_404_Request_NotFound_When_Id_Is_Not_A_Guid()
    {
        // Act: a rota só aceita GUIDs, então nenhum endpoint é encontrado
        var response = await _client.GetAsync("/api/users/not-a-guid");

        // Assert
        await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, "Request.NotFound");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Unsupported_Method_Returns_405_Problem_With_Allow_Header()
    {
        // Act
        var response = await _client.DeleteAsync($"/api/users/{Guid.NewGuid()}");

        // Assert
        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.MethodNotAllowed, "Request.MethodNotAllowed");
        problem.GetProperty("title").GetString().Should().Be(FrameworkMessages.TitleFor((int)HttpStatusCode.MethodNotAllowed));
        response.Content.Headers.Allow.Should().Equal("GET");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Unsupported_Content_Type_Returns_415_Problem()
    {
        // Act
        var response = await _client.PostAsync("/api/users",
                                               new StringContent("Ada Lovelace", Encoding.UTF8, "text/plain"));

        // Assert
        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.UnsupportedMediaType, "Request.UnsupportedMediaType");
        problem.GetProperty("title").GetString().Should().Be(FrameworkMessages.TitleFor((int)HttpStatusCode.UnsupportedMediaType));
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Empty_Body_Returns_400_With_Portuguese_Message()
    {
        // Act
        var response = await _client.PostAsync("/api/users", new StringContent("", Encoding.UTF8, "application/json"));

        // Assert
        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "Request.Invalid");
        problem.GetProperty("title").GetString().Should().Be(FrameworkMessages.ValidationTitle);
        var messages = problem.GetProperty("errors").EnumerateObject()
                              .SelectMany(field => field.Value.EnumerateArray())
                              .Select(message => message.GetString());
        messages.Should().Contain("O corpo da requisição é obrigatório e não pode estar vazio.");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Unreadable_Json_Does_Not_Leak_Internal_Type_Names()
    {
        // Act: um número onde se espera uma string
        var response = await _client.PostAsync("/api/users",
                                               new StringContent("""{ "name": 123, "surname": "Doe", "email": "a@doe.com" }""",
                                                                 Encoding.UTF8,
                                                                 "application/json"));

        // Assert
        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "Request.Invalid");
        problem.GetProperty("title").GetString().Should().Be(FrameworkMessages.ValidationTitle);
        problem.GetProperty("errors").GetProperty("$.name")[0].GetString().Should().Be(FrameworkMessages.InvalidInput);
        problem.GetRawText().Should().NotContain("CqrsApiExample.Contracts");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task OpenApi_Document_Describes_The_Users_Endpoints()
    {
        // Act
        var document = await _client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");

        // Assert
        var createResponses = document.GetProperty("paths").GetProperty("/api/Users")
                                      .GetProperty("post").GetProperty("responses");
        createResponses.EnumerateObject().Select(response => response.Name)
                       .Should().BeEquivalentTo(["201", "400", "409", "429", "500"]);
    }

    private static string NewEmail() => $"user-{Guid.NewGuid():N}@doe.com";

    /// <summary>O primeiro email chega, e nenhum segundo vem depois durante várias consultas do outbox.</summary>
    private async Task ExactlyOneEmailAsync(string email)
    {
        await Eventually.AssertAsync(() => _factory.Emails.Sent.Count(sent => sent.To == email).Should().Be(1));
        await Eventually.StaysTrueAsync(() => _factory.Emails.Sent.Count(sent => sent.To == email).Should().Be(1));
    }
}
