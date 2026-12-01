namespace CqrsApiExample.Domain.Common.Models;

/// <summary>
///     Algo significativo que aconteceu no domínio. Levantado pelos agregados, gravado no
///     outbox pela unit of work na mesma transação das mudanças e entregue depois aos
///     handlers pelo <c>OutboxProcessor</c>, em segundo plano.
/// </summary>
public interface IDomainEvent;
