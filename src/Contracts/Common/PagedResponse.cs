namespace CqrsApiExample.Contracts.Common;

/// <summary>Uma página de uma lista. Peça a próxima com <c>?page=</c> até <see cref="Page"/> chegar a <see cref="TotalPages"/>.</summary>
/// <param name="Items">Os itens desta página.</param>
/// <param name="Page">O número desta página, a partir de 1.</param>
/// <param name="PageSize">O número máximo de itens por página.</param>
/// <param name="TotalCount">Quantos itens a lista inteira tem.</param>
/// <param name="TotalPages">Quantas páginas a lista tem.</param>
public record PagedResponse<T>(IReadOnlyList<T> Items,
                               int Page,
                               int PageSize,
                               int TotalCount,
                               int TotalPages);
