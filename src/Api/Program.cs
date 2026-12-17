using CqrsApiExample.Api.Common.Configuration;
using CqrsApiExample.Api.Common.Security;
using CqrsApiExample.Application;
using CqrsApiExample.Infrastructure;
using CqrsApiExample.Infrastructure.Data;

namespace CqrsApiExample.Api;

// Pública para os testes de integração poderem usar WebApplicationFactory<Program>.
public class Program
{
    // O maior corpo de requisição que o Kestrel aceita. A API só recebe documentos JSON pequenos, então
    // qualquer coisa maior é recusada (413) antes de ser lida para a memória.
    private const long MaxRequestBodyBytes = 64 * 1024;

    private static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        {
            // Configuração e feature flags do App Configuration, se houver.
            builder.AddAppConfigurationIfConfigured();

            builder.Services.AddPresentation()
                            .AddApplication()
                            .AddInfrastructure()
                            .AddPersistence(builder.Configuration)
                            .AddObservability(builder.Configuration);

            // Só no Kestrel: o servidor de testes (WebApplicationFactory) ignora estes limites.
            builder.WebHost.ConfigureKestrel(kestrel =>
            {
                // Sem o header "Server: Kestrel": ele diz a um atacante o que pesquisar.
                kestrel.AddServerHeader = false;
                kestrel.Limits.MaxRequestBodySize = MaxRequestBodyBytes;
            });
        }

        var app = builder.Build();
        {
            app.UseExceptionHandler();
            // Respostas 4xx/5xx vazias (rota desconhecida, método errado, 401, 429) ganham um corpo ProblemDetails.
            app.UseStatusCodePages();
            // nosniff, proibição de frames, sem referrer e uma CSP em toda resposta, incluindo as de erro.
            app.UseMiddleware<SecurityHeadersMiddleware>();
            // Relê o App Configuration (sem esperar) quando passa o intervalo.
            app.UseAppConfigurationIfConfigured();

            if (app.Environment.IsDevelopment())
            {
                await app.Services.InitialiseDatabaseAsync();

                // /openapi/v1.json. Anônimo: senão a política fallback exigiria um token
                // para ler o documento que explica como obter um.
                app.MapOpenApi().AllowAnonymous();
                app.UseSwaggerUI(options =>          // /swagger
                    options.SwaggerEndpoint("/openapi/v1.json", "CqrsApiExample v1"));
            }
            else
            {
                // Diz aos navegadores para, daqui em diante, usar só HTTPS com este host. Não em Development,
                // onde o navegador guardaria isso para o localhost.
                app.UseHsts();
            }

            app.UseHttpsRedirection();

            // Antes da autenticação: um preflight de CORS não leva token e ainda assim precisa ser respondido.
            app.UseCors();

            // Quem está chamando (lê o token bearer), depois se ainda tem requisições sobrando (pela chave
            // desse usuário, ou pelo IP), depois se pode chamar o endpoint (a política fallback exige um
            // token válido em todo endpoint sem [AllowAnonymous]). Nesta ordem.
            app.UseAuthentication();
            app.UseRateLimiter();
            app.UseAuthorization();

            app.MapControllers();

            await app.RunAsync();
        }
    }
}
