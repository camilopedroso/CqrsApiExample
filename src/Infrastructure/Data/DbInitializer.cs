using CqrsApiExample.Application.Common.Interfaces.Authentication;
using CqrsApiExample.Domain.UserAggregate;
using CqrsApiExample.Infrastructure.Persistence;
using CqrsApiExample.Infrastructure.Persistence.DataModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CqrsApiExample.Infrastructure.Data;

public static class DbInitializer
{
    /// <summary>
    ///     A senha do usuário do seed, para um banco de desenvolvimento novo ter alguém com quem fazer login
    ///     (<c>jane.doe@example.com</c>, uma administradora). Só em Development: nenhum outro ambiente recebe seed.
    /// </summary>
    public const string SeedUserPassword = "JaneDoe.Dev.2026";

    private const string DatabaseConnectionStringName = "Database";
    private const string MigrationsConnectionStringName = "Migrations";

    /// <summary>
    ///     Aplica as migrations pendentes, cria o login de privilégio mínimo da API e faz o seed do banco.
    ///     Feito para o desenvolvimento local; nos outros ambientes, aplique as migrations como um passo
    ///     do deploy (por exemplo, com um migration bundle) e crie o login uma vez.
    /// </summary>
    /// <remarks>
    ///     Tudo aqui roda pela <c>ConnectionStrings:Migrations</c> (o login <c>sa</c> em
    ///     Development), e cai para a <c>ConnectionStrings:Database</c> quando ela não existe. A própria
    ///     API usa a <c>Database</c>, cujo login só pode ler e gravar linhas: ele não conseguiria criar
    ///     tabelas, papéis ou logins.
    /// </remarks>
    public static async Task InitialiseDatabaseAsync(this IServiceProvider services,
                                                     CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();

        string applicationConnectionString = configuration.GetConnectionString(DatabaseConnectionStringName)
                                             ?? throw new InvalidOperationException($"Connection string '{DatabaseConnectionStringName}' não encontrada.");
        string migrationsConnectionString = configuration.GetConnectionString(MigrationsConnectionStringName)
                                            ?? applicationConnectionString;

        // Só este contexto: o resto da aplicação continua com a conexão de privilégio mínimo.
        context.Database.SetConnectionString(migrationsConnectionString);

        await context.Database.MigrateAsync(cancellationToken);
        await DevelopmentDatabaseLogin.EnsureAsync(migrationsConnectionString, applicationConnectionString, cancellationToken);
        await SeedAsync(context, passwordHasher, cancellationToken);
    }

    private static async Task SeedAsync(ApplicationDbContext context,
                                        IPasswordHasher passwordHasher,
                                        CancellationToken cancellationToken)
    {
        if (await context.Users.AnyAsync(cancellationToken))
        {
            return;
        }

        string passwordHash = passwordHasher.Hash(SeedUserPassword);

        User jane = User.Create("Jane", "Doe", "jane.doe@example.com", passwordHash).Value;

        // A usuária do seed é a administradora, para um banco novo ter alguém que possa listar usuários.
        jane.GrantAdmin();

        // Gravada pelo data model, direto no contexto: o seed não passa pela
        // unit of work, então o evento de boas-vindas não vai ao outbox.
        UserDataModel janeDataModel = DataModelMapper.ToDataModel(jane);
        context.Users.Add(janeDataModel);
        await context.SaveChangesAsync(cancellationToken);
    }
}
