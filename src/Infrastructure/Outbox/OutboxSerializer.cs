using System.Text.Json;
using CqrsApiExample.Domain.Common.Models;

namespace CqrsApiExample.Infrastructure.Outbox;

/// <summary>
///     Grava os eventos de domínio como (nome do tipo, JSON). Os tipos só são resolvidos
///     entre os eventos de domínio conhecidos, nunca a partir de um nome de tipo qualquer
///     vindo do banco. Renomear ou mover um tipo de evento quebra as mensagens pendentes com
///     o nome antigo, então trate os nomes e formatos dos eventos como um contrato.
/// </summary>
internal static class OutboxSerializer
{
    private static readonly Dictionary<string, Type> KnownEventTypes =
        typeof(IDomainEvent).Assembly.GetTypes()
                            .Where(type => type is { IsClass: true, IsAbstract: false }
                                           && typeof(IDomainEvent).IsAssignableFrom(type))
                            .ToDictionary(type => type.FullName!);

    public static (string Type, string Content) Serialize(IDomainEvent domainEvent)
    {
        var type = domainEvent.GetType();
        return (type.FullName!, JsonSerializer.Serialize(domainEvent, type));
    }

    public static IDomainEvent Deserialize(string typeName, string content)
    {
        if (!KnownEventTypes.TryGetValue(typeName, out var type))
        {
            throw new InvalidOperationException($"Tipo de evento de domínio desconhecido: '{typeName}'.");
        }

        return (IDomainEvent)(JsonSerializer.Deserialize(content, type)
                              ?? throw new InvalidOperationException($"Conteúdo vazio para '{typeName}'."));
    }
}
