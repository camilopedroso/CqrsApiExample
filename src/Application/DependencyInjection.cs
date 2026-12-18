using System.Globalization;
using System.Reflection;
using CqrsApiExample.Application.Common.Decorators;
using CqrsApiExample.Application.Common.Events;
using CqrsApiExample.Application.Common.Messaging;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FeatureManagement;
using Implementation = (System.Type Interface, System.Type Type);

namespace CqrsApiExample.Application;

/// <summary>
///     Registra a camada Application: os request handlers (envolvidos nos
///     decorators), os validators e os handlers de eventos de domínio. Tudo
///     é encontrado por varredura do assembly, então basta criar a classe;
///     nada é registrado à mão.
/// </summary>
/// <remarks>
///     Chamado pelo <c>Program.cs</c> como parte de
///     <c>AddPresentation().AddApplication()</c>
///     <c>.AddInfrastructure().AddPersistence(config)</c>.
///     Não há biblioteca de mediator: é esta classe que liga um controller
///     que pede um <c>IRequestHandler&lt;TRequest, TResult&gt;</c> ao
///     handler que o implementa.
/// </remarks>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(
        this IServiceCollection services)
    {
        // Todas as varreduras abaixo olham só para este assembly
        // (CqrsApiExample.Application).
        Assembly assembly = typeof(DependencyInjection).Assembly;

        AddRequestHandlers(services, assembly);

        // Todo IValidator<T> do assembly; o ValidationDecorator escolhe o
        // do seu request, se houver.
        services.AddValidatorsFromAssembly(assembly);

        // Usado pelo outbox (Infrastructure) para rodar os handlers de cada
        // evento gravado.
        services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>();
        AddDomainEventHandlers(services, assembly);

        // Feature flags (IFeatureManager), lidas da seção FeatureManagement
        // da configuração: o appsettings.json ou o Azure App Configuration.
        services.AddFeatureManagement();

        // As mensagens de validação não podem depender da cultura da
        // máquina que roda a API. Toda regra define a própria mensagem
        // (WithMessage); esta cultura só vale para uma regra que esqueça
        // de defini-la, e garante que até essa responda em português.
        CultureInfo portuguese = CultureInfo.GetCultureInfo("pt-BR");
        ValidatorOptions.Global.LanguageManager.Culture = portuguese;

        return services;
    }

    /// <summary>
    ///     Registra todo <see cref="IRequestHandler{TRequest,TResult}"/>
    ///     envolvido nos decorators, do mais externo para o mais interno:
    ///     logging → autorização → validação → handler. Os tipos fechados
    ///     dos decorators são montados aqui, então um handler que viole as
    ///     restrições deles falha na inicialização, e não no primeiro
    ///     request.
    /// </summary>
    private static void AddRequestHandlers(
        IServiceCollection services, Assembly assembly)
    {
        // *decorator*
        // Do mais interno para o mais externo: cada decorator envolve o
        // anterior, então o último da lista (LoggingDecorator) é o mais
        // externo, o que o controller de fato recebe. Para adicionar uma
        // preocupação transversal, escreva outro decorator e acrescente-o
        // aqui.
        // COMO FUNCIONA
        // Controller
        // └─ LoggingDecorator.Handle começa o cronômetro
        //      └─ AuthorizationDecorator    401 / 403 ? devolve a falha e para aqui
        //           └─ ValidationDecorator inválido? devolve os erros e para aqui
        //                └─ Handler faz o trabalho
        //            ←  ←  ←  o Result volta pelo mesmo caminho
        //  ←  Logging registra o tempo e, se falhou, os códigos de erro
        Type[] decoratorsInnermostFirst =
        [
            typeof(ValidationDecorator<,>), // o mais interno, último a ser executado
            typeof(AuthorizationDecorator<,>),
            typeof(LoggingDecorator<,>)     // o mais externo, primeiro a ser executado
        ];

        // Este é o critério para buscar quem será embrulhado.
        Type openHandlerInterface = typeof(IRequestHandler<,>);

        // FindImplementations retorna as implementações concretas que serão
        // embrulhadas pelos decorators, como pares (interface, classe). Por
        // exemplo (IRequestHandler<CreateUserCommand, Result<UserDto>>,
        // CreateUserCommandHandler).
        List<Implementation> handlers =
            FindImplementations(assembly, openHandlerInterface);

        foreach (var (handlerInterface, handlerType) in handlers)
        {
            // [TRequest, TResult], por exemplo [CreateUserCommand,
            // Result<UserDto>].
            Type[] typeArguments = handlerInterface.GetGenericArguments();

            // Fecha os genéricos abertos:
            // ValidationDecorator<CreateUserCommand, Result<UserDto>>, ...
            // O MakeGenericType checa as restrições dos decorators (TResult
            // precisa implementar IFailureResult, o que na prática significa
            // Result<T>) e roda agora, na inicialização, então um handler que
            // as viole impede a aplicação de subir.
            Type[] decoratorTypes =
            [
                .. decoratorsInnermostFirst.Select(
                    decorator => decorator.MakeGenericType(typeArguments))
            ];

            // O handler concreto é registrado pelo próprio tipo, para que a
            // factory abaixo consiga resolvê-lo com as suas dependências
            // (repositórios, unit of work...).
            services.AddScoped(handlerType);

            // A interface é registrada com uma factory que monta a cadeia uma
            // vez por escopo (request). Quem pede
            // IRequestHandler<TRequest, TResult> recebe o decorator mais
            // externo.
            services.AddScoped(handlerInterface, BuildDecoratedHandler);

            // Devolve LoggingDecorator → AuthorizationDecorator →
            // ValidationDecorator → o handler.
            object BuildDecoratedHandler(IServiceProvider serviceProvider)
            {
                object handler =
                    serviceProvider.GetRequiredService(handlerType);

                foreach (Type decoratorType in decoratorTypes)
                {
                    // Cria o decorator passando o handler atual como o seu
                    // handler interno; os outros parâmetros do construtor
                    // (ILogger, ICurrentUser, IValidator...) vêm do container.
                    object decorator = ActivatorUtilities.CreateInstance(
                        serviceProvider,
                        decoratorType,
                        handler);
                    handler = decorator;
                }

                return handler;
            }
        }
    }

    /// <summary>
    ///     Registra todo <see cref="IDomainEventHandler{TEvent}"/>. Um
    ///     evento pode ter vários handlers: o dispatcher resolve todos com
    ///     <c>GetServices</c>. Eles não são decorados; o outbox registra,
    ///     repete e loga cada um.
    /// </summary>
    private static void AddDomainEventHandlers(
        IServiceCollection services, Assembly assembly)
    {
        Type openEventHandlerInterface = typeof(IDomainEventHandler<>);

        // Por exemplo (IDomainEventHandler<UserCreatedDomainEvent>,
        // SendWelcomeEmailWhenUserCreated).
        List<Implementation> eventHandlers =
            FindImplementations(assembly, openEventHandlerInterface);

        foreach (var (handlerInterface, handlerType) in eventHandlers)
        {
            services.AddScoped(handlerInterface, handlerType);
        }
    }

    /// <summary>
    ///     As classes concretas que fecham
    ///     <paramref name="openGenericInterface"/>, como pares (interface,
    ///     classe). Os decorators são genéricos abertos, então ficam de fora.
    /// </summary>
    /// <remarks>
    ///     Uma classe que implemente a interface mais de uma vez (para dois
    ///     requests, digamos) gera um par por interface fechada.
    /// </remarks>
    private static List<Implementation> FindImplementations(
        Assembly assembly, Type openGenericInterface)
    {
        Type[] types = assembly.GetTypes();

        // Listas, não queries lazy, para que cada etapa possa ser
        // inspecionada no debugger.
        List<Type> concreteClasses = [.. types.Where(IsConcreteClass)];

        List<Implementation> implementations =
            [.. concreteClasses.SelectMany(ImplementationsOf)];

        return implementations;

        // Não é interface, classe abstrata nem genérico aberto (como os
        // decorators).
        static bool IsConcreteClass(Type type) =>
            type is
            {
                IsClass: true,
                IsAbstract: false,
                IsGenericTypeDefinition: false
            };

        // IRequestHandler<CreateUserCommand, Result<UserDto>> fecha
        // IRequestHandler<,>.
        bool ClosesOpenGenericInterface(Type @interface) =>
            @interface.IsGenericType
            && @interface.GetGenericTypeDefinition() == openGenericInterface;

        IEnumerable<Implementation> ImplementationsOf(Type type) =>
            type.GetInterfaces()
                .Where(ClosesOpenGenericInterface)
                .Select(@interface => (@interface, type));
    }
}
