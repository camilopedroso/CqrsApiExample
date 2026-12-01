namespace CqrsApiExample.Domain.Common.Models;

/// <summary>
///     Algo significativo que aconteceu no domínio. Levantado pelos agregados e
///     publicado pela camada de persistência depois que as mudanças são salvas.
/// </summary>
public interface IDomainEvent;
