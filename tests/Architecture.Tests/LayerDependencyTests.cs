using FluentAssertions;
using NetArchTest.Rules;

namespace CqrsApiExample.Architecture.Tests;

/// <summary>
///     As dependências apontam para dentro: Domain ← Application ← Infrastructure / API.
///     Estas regras leem o IL compilado, então uma dependência proibida faz o
///     pipeline de build falhar mesmo que compile.
/// </summary>
public class LayerDependencyTests
{
    [Fact]
    [Trait("Category", "Architecture")]
    public void Domain_Should_Not_Know_About_Persistence_Or_Frameworks()
    {
        Types.InAssembly(Layers.Domain)
             .ShouldNot()
             .HaveDependencyOnAny("Microsoft.EntityFrameworkCore",
                                  "System.ComponentModel.DataAnnotations",
                                  "MediatR",
                                  "FluentValidation",
                                  "Microsoft.AspNetCore",
                                  "Microsoft.Extensions")
             .GetResult()
             .ShouldPass("o domínio não sabe de persistência nem de frameworks");
    }

    [Fact]
    [Trait("Category", "Architecture")]
    public void Domain_Should_Not_Depend_On_Other_Layers()
    {
        Types.InAssembly(Layers.Domain)
             .ShouldNot()
             .HaveDependencyOnAny("CqrsApiExample.Application", "CqrsApiExample.Infrastructure", "CqrsApiExample.Api", "CqrsApiExample.Contracts")
             .GetResult()
             .ShouldPass("o domínio é a camada mais interna");
    }

    [Fact]
    [Trait("Category", "Architecture")]
    public void Domain_Assembly_Should_Reference_Only_The_Base_Class_Library()
    {
        Layers.Domain.GetReferencedAssemblies()
              .Select(reference => reference.Name)
              .Should().OnlyContain(name => name!.StartsWith("System"),
                                    "o projeto do domínio não referencia nenhum pacote nem outro projeto");
    }

    [Fact]
    [Trait("Category", "Architecture")]
    public void No_Layer_Should_Depend_On_MediatR()
    {
        foreach (var layer in new[] { Layers.Domain, Layers.Application, Layers.Infrastructure, Layers.Api, Layers.Contracts })
        {
            Types.InAssembly(layer)
                 .ShouldNot()
                 .HaveDependencyOnAny("MediatR")
                 .GetResult()
                 .ShouldPass($"{layer.GetName().Name} usa os handlers e decorators do próprio projeto");
        }
    }

    [Fact]
    [Trait("Category", "Architecture")]
    public void Application_Should_Not_Depend_On_Infrastructure_Api_Or_Data_Access()
    {
        Types.InAssembly(Layers.Application)
             .ShouldNot()
             .HaveDependencyOnAny("CqrsApiExample.Infrastructure",
                                  "CqrsApiExample.Api",
                                  "CqrsApiExample.Contracts",
                                  "Microsoft.EntityFrameworkCore",
                                  "Microsoft.Data.SqlClient",
                                  "Microsoft.AspNetCore")
             .GetResult()
             .ShouldPass("a Application define as abstrações e as camadas de fora as implementam");
    }

    [Fact]
    [Trait("Category", "Architecture")]
    public void Infrastructure_Should_Not_Depend_On_Api_Or_Web()
    {
        Types.InAssembly(Layers.Infrastructure)
             .ShouldNot()
             .HaveDependencyOnAny("CqrsApiExample.Api", "CqrsApiExample.Contracts", "Microsoft.AspNetCore")
             .GetResult()
             .ShouldPass("a Infrastructure não depende da camada de apresentação");
    }

    [Fact]
    [Trait("Category", "Architecture")]
    public void Contracts_Should_Not_Depend_On_Any_Layer()
    {
        Types.InAssembly(Layers.Contracts)
             .ShouldNot()
             .HaveDependencyOnAny("CqrsApiExample.Domain", "CqrsApiExample.Application", "CqrsApiExample.Infrastructure", "CqrsApiExample.Api")
             .GetResult()
             .ShouldPass("os contratos HTTP são DTOs simples, que os clientes da API podem compartilhar");
    }

    [Fact]
    [Trait("Category", "Architecture")]
    public void Api_Should_Not_Use_Domain_Entities_Or_Data_Access()
    {
        Types.InAssembly(Layers.Api)
             .ShouldNot()
             .HaveDependencyOnAny("CqrsApiExample.Domain.UserAggregate",
                                  "CqrsApiExample.Infrastructure.Persistence",
                                  "Microsoft.EntityFrameworkCore")
             .GetResult()
             .ShouldPass("a API trabalha com read models e contratos; as entidades ficam na Application");
    }
}
